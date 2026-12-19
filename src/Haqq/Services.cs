using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Caching.Distributed;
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

/// <summary>يبعت التسجيل والنص المرجعي لخدمة الـ AI (Haqq:Ai:Url). مفيش نتائج وهمية لو الخدمة مش متظبطة. لو الخدمة فشلت (شبكة أو 5xx أو timeout) بيعيد المحاولة أوتوماتيك (Haqq:Ai:Retries، الافتراضي 2).</summary>
public class HttpSpeechAnalyzer(HttpClient http, IConfiguration config, ILogger<HttpSpeechAnalyzer> log) : ISpeechAnalyzer
{
    public async Task<AiResult> AnalyzeAsync(string audioPath, string referenceText, CancellationToken ct)
    {
        var url = config["Haqq:Ai:Url"];
        if (string.IsNullOrWhiteSpace(url)) throw new AiUnavailableException("ai_not_configured");
        var retries = int.TryParse(config["Haqq:Ai:Retries"], out var n) && n >= 0 ? n : 2;
        for (var attempt = 0; ; attempt++)
        {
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
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException && !ct.IsCancellationRequested)
            {
                if (attempt >= retries) throw new AiUnavailableException("ai_failed");
                log.LogWarning(e, "AI service call failed, retry {Attempt} of {Max}", attempt + 1, retries);
                await Task.Delay(TimeSpan.FromSeconds(attempt + 1), ct);
            }
            catch (JsonException) { throw new AiUnavailableException("ai_failed"); }
        }
    }
}

/// <summary>
/// التسجيلات خاصة: مفيش endpoint بيرجعها. لو إعدادات Haqq:R2 متظبطة بتترفع على Cloudflare R2،
/// ولو لأ بتفضل في فولدر محلي. الفولدر المحلي بيشتغل كمان كنسخة مؤقتة لإرسال الملف لخدمة الـ AI.
/// </summary>
public class RecordingStore(IConfiguration config, IWebHostEnvironment env)
{
    public const long MaxBytes = 10 * 1024 * 1024;
    static readonly string[] Allowed = [".wav", ".mp3", ".m4a", ".aac", ".ogg", ".webm"];
    string Root => config["Haqq:RecordingsPath"] ?? Path.Combine(env.ContentRootPath, "recordings");
    string Bucket => config["Haqq:R2:Bucket"] ?? "";
    public bool UsesR2 => Bucket != "" && !string.IsNullOrWhiteSpace(config["Haqq:R2:AccountId"]);

    IAmazonS3? _s3;
    IAmazonS3 S3 => _s3 ??= new AmazonS3Client(
        new BasicAWSCredentials(config["Haqq:R2:AccessKeyId"], config["Haqq:R2:SecretAccessKey"]),
        new AmazonS3Config { ServiceURL = $"https://{config["Haqq:R2:AccountId"]}.r2.cloudflarestorage.com", ForcePathStyle = true });

    public static bool IsValid(IFormFile? f) =>
        f is { Length: > 0 and <= MaxBytes } && Allowed.Contains(Path.GetExtension(f.FileName).ToLowerInvariant());

    public async Task<string> SaveAsync(IFormFile f, CancellationToken ct)
    {
        Directory.CreateDirectory(Root);
        var name = $"{Guid.NewGuid():N}{Path.GetExtension(f.FileName).ToLowerInvariant()}";
        var local = Path.Combine(Root, name);
        await using (var target = File.Create(local)) await f.CopyToAsync(target, ct);
        if (UsesR2)
            await S3.PutObjectAsync(new PutObjectRequest { BucketName = Bucket, Key = name, FilePath = local, DisablePayloadSigning = true }, ct);
        return name;
    }

    /// <summary>مسار ملف محلي للتسجيل؛ لو مش موجود محلياً وR2 شغال بينزّله. بيرجع null لو التسجيل مش موجود.</summary>
    public async Task<string?> LocalPathAsync(string name, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var local = Path.Combine(Root, Path.GetFileName(name));
        if (File.Exists(local)) return local;
        if (!UsesR2) return null;
        try
        {
            Directory.CreateDirectory(Root);
            using var obj = await S3.GetObjectAsync(Bucket, Path.GetFileName(name), ct);
            await obj.WriteResponseStreamToFileAsync(local, false, ct);
            return local;
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public async Task DeleteOlderThanAsync(DateTime utc, CancellationToken ct)
    {
        if (Directory.Exists(Root))
            foreach (var f in Directory.GetFiles(Root))
                if (File.GetLastWriteTimeUtc(f) < utc) File.Delete(f);
        if (!UsesR2) return;
        var req = new ListObjectsV2Request { BucketName = Bucket };
        ListObjectsV2Response page;
        do
        {
            page = await S3.ListObjectsV2Async(req, ct);
            foreach (var o in page.S3Objects.Where(o => o.LastModified.ToUniversalTime() < utc))
                await S3.DeleteObjectAsync(Bucket, o.Key, ct);
            req.ContinuationToken = page.NextContinuationToken;
        }
        while (page.IsTruncated);
    }
}

/// <summary>كاش للبيانات اللي بتتغير نادراً (Redis لو Redis:Connection متظبط، وإلا ذاكرة السيرفر).</summary>
public static class CacheExtensions
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<T> GetOrCreateAsync<T>(this IDistributedCache cache, string key, TimeSpan ttl, Func<Task<T>> create)
    {
        try
        {
            var hit = await cache.GetStringAsync(key);
            if (hit is not null) return JsonSerializer.Deserialize<T>(hit, Json)!;
        }
        catch (Exception) { /* لو الكاش واقع نكمل من الداتابيز */ }
        var value = await create();
        try
        {
            await cache.SetStringAsync(key, JsonSerializer.Serialize(value, Json),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl });
        }
        catch (Exception) { }
        return value;
    }

    public static async Task TryRemoveAsync(this IDistributedCache cache, params string[] keys)
    {
        foreach (var k in keys) { try { await cache.RemoveAsync(k); } catch (Exception) { } }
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
                await store.DeleteOlderThanAsync(now.AddDays(-30), ct);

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
