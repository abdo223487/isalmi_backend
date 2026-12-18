using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using IslamiApi.Data;
using IslamiApi.Models;
using IslamiApi.Services;

namespace IslamiApi.Haqq;

public record AiError(int? WordId, int? AyahId, int? LessonId, string? Word, string ErrorType, string? Expected, string? Actual, string? Feedback);
public record AiResult(decimal Accuracy, string? Transcript, List<AiError>? Errors);

public class AiUnavailableException(string code) : Exception(code);

public interface ISpeechAnalyzer
{
    Task<AiResult> AnalyzeAsync(string audioPath, string referenceText, CancellationToken ct);
}

/// <summary>يبعت التسجيل والنص المرجعي لخدمة الـ AI (Haqq:Ai:Url). مفيش نتائج وهمية لو الخدمة مش متظبطة.</summary>
public class HttpSpeechAnalyzer(HttpClient http, IConfiguration config) : ISpeechAnalyzer
{
    public async Task<AiResult> AnalyzeAsync(string audioPath, string referenceText, CancellationToken ct)
    {
        var url = config["Haqq:Ai:Url"];
        if (string.IsNullOrWhiteSpace(url)) throw new AiUnavailableException("ai_not_configured");
        try
        {
            await using var file = File.OpenRead(audioPath);
            using var form = new MultipartFormDataContent
            {
                { new StreamContent(file), "audio", Path.GetFileName(audioPath) },
                { new StringContent(referenceText, Encoding.UTF8), "referenceText" },
            };
            using var res = await http.PostAsync(url, form, ct);
            res.EnsureSuccessStatusCode();
            var result = JsonSerializer.Deserialize<AiResult>(await res.Content.ReadAsStringAsync(ct),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (result is null || result.Accuracy is < 0 or > 100) throw new AiUnavailableException("ai_bad_response");
            return result;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or IOException)
        {
            throw new AiUnavailableException("ai_failed");
        }
    }
}

/// <summary>التسجيلات خاصة: بتتحفظ بره wwwroot ومفيش endpoint بيرجعها.</summary>
public class RecordingStore(IConfiguration config, IWebHostEnvironment env)
{
    public const long MaxBytes = 10 * 1024 * 1024;
    static readonly string[] Allowed = [".wav", ".mp3", ".m4a", ".aac", ".ogg", ".webm"];
    string Root => config["Haqq:RecordingsPath"] ?? Path.Combine(env.ContentRootPath, "recordings");

    public static bool IsValid(IFormFile? f) =>
        f is { Length: > 0 and <= MaxBytes } && Allowed.Contains(Path.GetExtension(f.FileName).ToLowerInvariant());

    public async Task<string> SaveAsync(IFormFile f, CancellationToken ct)
    {
        Directory.CreateDirectory(Root);
        var name = $"{Guid.NewGuid():N}{Path.GetExtension(f.FileName).ToLowerInvariant()}";
        await using var target = File.Create(Path.Combine(Root, name));
        await f.CopyToAsync(target, ct);
        return name;
    }

    public string FullPath(string name) => Path.Combine(Root, Path.GetFileName(name));

    public void DeleteOlderThan(DateTime utc)
    {
        if (!Directory.Exists(Root)) return;
        foreach (var f in Directory.GetFiles(Root))
            if (File.GetLastWriteTimeUtc(f) < utc) File.Delete(f);
    }
}

public static class Codes
{
    const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public static string New(int length) =>
        new(Enumerable.Range(0, length).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]).ToArray());
    public static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant())));
}

public class EmailSender(IConfiguration config, IWebHostEnvironment env, ILogger<EmailSender> log)
{
    public bool IsAvailable => !string.IsNullOrWhiteSpace(config["Smtp:Host"]) || env.IsDevelopment();

    public async Task SendAsync(string to, string subject, string body)
    {
        var host = config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            log.LogWarning("DEV ONLY email to {To}: {Body}", to, body);
            return;
        }
        using var smtp = new SmtpClient(host, int.Parse(config["Smtp:Port"] ?? "587"))
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(config["Smtp:User"], config["Smtp:Password"]),
        };
        await smtp.SendMailAsync(config["Smtp:From"] ?? config["Smtp:User"]!, to, subject, body);
    }
}

public class AchievementService(HaqqDbContext db)
{
    /// <summary>criteria بالشكل: completed_lessons>=N أو memorised_ayahs>=N</summary>
    public async Task EvaluateAsync(int userId)
    {
        var values = new Dictionary<string, int>
        {
            ["completed_lessons"] = await db.LessonProgresses.CountAsync(p => p.UserId == userId && p.IsCompleted),
            ["memorised_ayahs"] = await db.GoalAyahs.CountAsync(a => a.IsCompleted
                && db.MemorisationGoals.Any(g => g.Id == a.GoalId && g.UserId == userId)),
        };
        var earned = await db.UserAchievements.Where(u => u.UserId == userId).Select(u => u.AchievementId).ToListAsync();
        foreach (var a in await db.Achievements.ToListAsync())
        {
            var parts = a.Criteria.Split(">=", StringSplitOptions.TrimEntries);
            if (!earned.Contains(a.Id) && parts.Length == 2 && values.TryGetValue(parts[0], out var v)
                && int.TryParse(parts[1], out var min) && v >= min)
                db.UserAchievements.Add(new UserAchievement { UserId = userId, AchievementId = a.Id, EarnedAt = DateTime.UtcNow });
        }
        await db.SaveChangesAsync();
    }
}

/// <summary>الـ daily job: مسح تسجيلات أقدم من 30 يوم، إنهاء الأهداف المتأخرة، وإنشاء مهام المراجعة.</summary>
public class DailyJob(IServiceScopeFactory scopes, RecordingStore store, ILogger<DailyJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<HaqqDbContext>();
                var now = DateTime.UtcNow;
                var today = DateOnly.FromDateTime(now);
                store.DeleteOlderThan(now.AddDays(-30));

                var late = await db.MemorisationGoals.Where(g => g.Status == "active" && g.DueDate < now).ToListAsync(ct);
                late.ForEach(g => g.Status = "expired");

                var done = await db.MemorisationGoals.Where(g => g.Status == "completed").ToListAsync(ct);
                foreach (var g in done)
                {
                    var last = await db.RevisionTasks.Where(t => t.GoalId == g.Id)
                        .OrderByDescending(t => t.DueDate).FirstOrDefaultAsync(ct);
                    var every = g.Frequency == "daily" ? 1 : 7;
                    if (last is null || (last.Status == "done" && last.DueDate.AddDays(every) <= today))
                        db.RevisionTasks.Add(new RevisionTask { GoalId = g.Id, DueDate = today, Status = "pending" });
                }
                await db.SaveChangesAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "Haqq daily job failed"); }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }
}

public static class HaqqInstaller
{
    public static async Task InstallAsync(IServiceProvider services, IConfiguration config)
    {
        var app = services.GetRequiredService<AppDbContext>();
        var haqq = services.GetRequiredService<HaqqDbContext>();

        // EnsureCreated مابيعملش حاجة لو الـ database فيها أي جدول، فبنتأكد من جداول التطبيق الأساسي بنفسنا
        var exists = await app.Database
            .SqlQueryRaw<bool>("select to_regclass('public.admins') is not null as \"Value\"").SingleAsync();
        if (!exists) await app.Database.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

        await using var stream = typeof(HaqqInstaller).Assembly.GetManifestResourceStream("haqq_schema.sql")!;
        var sql = await new StreamReader(stream).ReadToEndAsync();
        haqq.Database.SetCommandTimeout(600);
        await using var tx = await haqq.Database.BeginTransactionAsync();
        // ExecuteSqlRaw بيعتبر { } placeholders
        await haqq.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}"));
        await tx.CommitAsync();

        var email = config["Haqq:Admin:Email"]?.ToLower();
        var password = config["Haqq:Admin:Password"];
        if (!string.IsNullOrEmpty(email) && password is { Length: >= 8 } && !await app.Admins.AnyAsync(a => a.Email == email))
        {
            app.Admins.Add(new Admin { Email = email, PasswordHash = PasswordHelper.HashPassword(password),
                Name = "Admin", CreatedAt = DateTime.UtcNow, IsActive = true });
            await app.SaveChangesAsync();
        }
    }
}
