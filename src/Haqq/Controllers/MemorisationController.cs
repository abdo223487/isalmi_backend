using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IslamiApi.Haqq.Controllers;

public record GoalRequest(int SurahId, int StartAyahNumber, int EndAyahNumber, int TargetAyahCount, string Frequency, DateTime? DueDate);

[Route("api/memorisation")]
public class MemorisationController(HaqqDbContext db, RecordingStore store, ISpeechAnalyzer ai,
    AchievementService achievements, IConfiguration config) : LearnerController
{
    decimal PassAccuracy => decimal.Parse(config["Haqq:PassAccuracy"] ?? "80");

    [HttpPost("goals")]
    public async Task<IActionResult> Create(GoalRequest req)
    {
        var g = new MemorisationGoal { UserId = UserId, StartDate = DateTime.UtcNow, CreatedAt = DateTime.UtcNow };
        return await Save(g, req, isNew: true);
    }

    [HttpPut("goals/{id:int}")]
    public async Task<IActionResult> Edit(int id, GoalRequest req)
    {
        var g = await Owned(id);
        return g is null ? Error(404, "not_found") : await Save(g, req, isNew: false);
    }

    [HttpDelete("goals/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var g = await Owned(id);
        if (g is null) return Error(404, "not_found");
        db.MemorisationGoals.Remove(g);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("goals")]
    public async Task<IActionResult> Goals()
    {
        var goals = await db.MemorisationGoals.Where(g => g.UserId == UserId).OrderByDescending(g => g.CreatedAt).ToListAsync();
        var ids = goals.Select(g => g.Id).ToList();
        var done = (await db.GoalAyahs.Where(a => ids.Contains(a.GoalId) && a.IsCompleted).ToListAsync()).ToLookup(a => a.GoalId);
        return Ok(goals.Select(g => new { goal = g, completed = done[g.Id].Count(), remaining = g.TargetAyahCount - done[g.Id].Count() }));
    }

    [HttpGet("goals/{id:int}/content")]
    public async Task<IActionResult> Content(int id)
    {
        var g = await Owned(id);
        if (g is null) return Error(404, "not_found");
        var surah = await db.Surahs.FindAsync(g.SurahId);
        var ayahs = await RangeAyahs(g);
        // النص مخفي؛ الأصلي بيفضل في الباك للمقارنة
        return Ok(new { surah, ayahs = ayahs.Select(a => new { a.Id, a.Number, displayText = (string?)null }) });
    }

    [HttpGet("goals/{id:int}/progress")]
    public async Task<IActionResult> Progress(int id)
    {
        var g = await Owned(id);
        if (g is null) return Error(404, "not_found");
        var done = await db.GoalAyahs.CountAsync(a => a.GoalId == id && a.IsCompleted);
        return Ok(new { completed = done, remaining = g.TargetAyahCount - done,
            percentage = Math.Round(done * 100m / g.TargetAyahCount, 2), g.Status });
    }

    /// <summary>تسجيل التسميع: بيحفظ الملف ويقارنه آية بآية</summary>
    [HttpPost("goals/{id:int}/recording")]
    [RequestSizeLimit(RecordingStore.MaxBytes + 1024 * 1024)]
    public async Task<IActionResult> Record(int id, IFormFile file, CancellationToken ct)
    {
        var g = await Owned(id);
        if (g is null) return Error(404, "not_found");
        if (!RecordingStore.IsValid(file)) return Error(400, "invalid_recording");
        var attempt = new MemoAttempt { UserId = UserId, GoalId = id, Status = "pending",
            RecordingUrl = await store.SaveAsync(file, ct), CreatedAt = DateTime.UtcNow };
        db.MemoAttempts.Add(attempt);
        await db.SaveChangesAsync();
        return await Assess(g, attempt, ct);
    }

    /// <summary>إعادة تحليل تسجيل فشل من غير ما المستخدم يسجل تاني</summary>
    [HttpPost("attempts/{attemptId:int}/analyze")]
    public async Task<IActionResult> Retry(int attemptId, CancellationToken ct)
    {
        var a = await db.MemoAttempts.FirstOrDefaultAsync(x => x.Id == attemptId && x.UserId == UserId);
        if (a is null) return Error(404, "not_found");
        if (a.Status == "completed") return Error(409, "attempt_completed");
        return await Assess((await Owned(a.GoalId))!, a, ct);
    }

    async Task<IActionResult> Assess(MemorisationGoal g, MemoAttempt attempt, CancellationToken ct)
    {
        var path = store.FullPath(attempt.RecordingUrl);
        if (!System.IO.File.Exists(path)) return Error(400, "no_recording");
        var ayahs = await RangeAyahs(g);
        AiResult r;
        try { r = await ai.AnalyzeAsync(path, string.Join("\n", ayahs.Select(a => a.Text)), ct); }
        catch (AiUnavailableException e)
        {
            attempt.Status = "failed";
            await db.SaveChangesAsync();
            return StatusCode(503, new { error = e.Message, attemptId = attempt.Id });
        }

        var errors = r.Errors ?? [];
        // لو فيه أخطاء من غير ayahId مانقدرش نحدد الآيات الصح، فمابنعلمش أي آية
        var unlocated = errors.Any(e => e.AyahId is null || ayahs.All(a => a.Id != e.AyahId));
        if (unlocated || (errors.Count == 0 && r.Accuracy < PassAccuracy))
        {
            attempt.Status = "failed";
            await db.SaveChangesAsync();
            return StatusCode(502, new { error = "ai_errors_not_located", attemptId = attempt.Id });
        }

        var goalAyahs = await db.GoalAyahs.Where(x => x.GoalId == g.Id).ToListAsync();
        var checkedAyahs = new List<object>();
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var ayah in ayahs)
        {
            var mine = errors.Where(e => e.AyahId == ayah.Id).ToList();
            var row = new AttemptAyah { MemoAttemptId = attempt.Id, AyahId = ayah.Id,
                IsCorrect = mine.Count == 0, Accuracy = mine.Count == 0 ? 100 : r.Accuracy };
            db.AttemptAyahs.Add(row);
            await db.SaveChangesAsync();
            foreach (var e in mine)
            {
                var lesson = e.LessonId is { } l ? await db.Lessons.FindAsync(l) : null;
                db.MemoErrors.Add(new MemoError { AttemptAyahId = row.Id, LessonId = lesson?.Id,
                    ExpectedText = Text.Cut(e.Expected ?? e.Word, 255) ?? "", ActualText = Text.Cut(e.Actual, 255),
                    ErrorType = Text.Cut(e.ErrorType, 30) ?? "unknown", Feedback = Text.Cut(e.Feedback, 255) });
            }
            var target = goalAyahs.FirstOrDefault(x => x.AyahId == ayah.Id);
            if (target is not null)
            {
                target.IsCompleted = row.IsCorrect;
                target.CompletedAt = row.IsCorrect ? DateTime.UtcNow : null;
            }
            checkedAyahs.Add(new { ayahId = ayah.Id, row.IsCorrect, errors = mine });
        }
        attempt.Status = "completed";
        attempt.TranscribedText = r.Transcript;
        var all = goalAyahs.All(x => x.IsCompleted);
        g.Status = all ? "completed" : g.DueDate < DateTime.UtcNow ? "expired" : "active";
        if (all)
        {
            var open = await db.RevisionTasks.Where(t => t.GoalId == g.Id && t.Status == "pending").ToListAsync();
            open.ForEach(t => t.Status = "done");
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await achievements.EvaluateAsync(UserId);
        return Ok(new { attemptId = attempt.Id, r.Accuracy, goalStatus = g.Status, ayahs = checkedAyahs });
    }

    [HttpGet("/api/revision-plan")]
    public async Task<IActionResult> Plan()
    {
        var goals = await db.MemorisationGoals.Where(g => g.UserId == UserId).ToListAsync();
        var ids = goals.Select(g => g.Id).ToList();
        var tasks = await db.RevisionTasks.Where(t => ids.Contains(t.GoalId) && t.Status == "pending")
            .OrderBy(t => t.DueDate).ToListAsync();
        return Ok(new { available = tasks.Count > 0, tasks = tasks.Select(t => new { t.Id, t.DueDate, t.Status, goal = goals.First(g => g.Id == t.GoalId) }) });
    }

    async Task<IActionResult> Save(MemorisationGoal g, GoalRequest req, bool isNew)
    {
        var surah = await db.Surahs.FindAsync(req.SurahId);
        var frequency = req.Frequency?.ToLowerInvariant();
        var now = DateTime.UtcNow;
        var due = req.DueDate?.ToUniversalTime() ?? now.AddDays(frequency == "daily" ? 7 : 30);
        if (surah is null || frequency is not ("daily" or "weekly") || req.StartAyahNumber < 1
            || req.EndAyahNumber < req.StartAyahNumber || req.EndAyahNumber > surah.AyahCount
            || req.TargetAyahCount != req.EndAyahNumber - req.StartAyahNumber + 1 || due <= now)
            return Error(400, "invalid_goal");

        g.SurahId = req.SurahId; g.StartAyahNumber = req.StartAyahNumber; g.EndAyahNumber = req.EndAyahNumber;
        g.TargetAyahCount = req.TargetAyahCount; g.Frequency = frequency; g.DueDate = due; g.Status = "active";

        await using var tx = await db.Database.BeginTransactionAsync();
        if (isNew) db.MemorisationGoals.Add(g);
        await db.SaveChangesAsync();
        var wanted = (await RangeAyahs(g)).Select(a => a.Id).ToList();
        var current = await db.GoalAyahs.Where(a => a.GoalId == g.Id).ToListAsync();
        db.GoalAyahs.RemoveRange(current.Where(a => !wanted.Contains(a.AyahId)));
        db.GoalAyahs.AddRange(wanted.Where(id => current.All(a => a.AyahId != id))
            .Select(id => new GoalAyah { GoalId = g.Id, AyahId = id }));
        await db.SaveChangesAsync();
        if (await db.GoalAyahs.Where(a => a.GoalId == g.Id).AllAsync(a => a.IsCompleted)) g.Status = "completed";
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(g);
    }

    Task<MemorisationGoal?> Owned(int id) => db.MemorisationGoals.FirstOrDefaultAsync(g => g.Id == id && g.UserId == UserId);

    Task<List<Ayah>> RangeAyahs(MemorisationGoal g) => db.Ayahs
        .Where(a => a.SurahId == g.SurahId && a.Number >= g.StartAyahNumber && a.Number <= g.EndAyahNumber)
        .OrderBy(a => a.Number).ToListAsync();
}
