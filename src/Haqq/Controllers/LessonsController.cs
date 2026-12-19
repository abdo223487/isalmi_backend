using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IslamiApi.Haqq.Controllers;

[Route("api")]
public record LessonItem(int Id, string Title, string? Description, string? ImageUrl, string? ColorCode);

public class LessonsController(HaqqDbContext db, RecordingStore store, ISpeechAnalyzer ai,
    AchievementService achievements, IConfiguration config, Microsoft.Extensions.Caching.Distributed.IDistributedCache cache) : LearnerController
{
    decimal PassAccuracy => decimal.Parse(config["Haqq:PassAccuracy"] ?? "80");

    [HttpGet("lessons")]
    public async Task<IActionResult> List() => Ok(await cache.GetOrCreateAsync("haqq:lessons", TimeSpan.FromMinutes(10),
        () => db.Lessons.OrderBy(l => l.Id)
            .Select(l => new LessonItem(l.Id, l.Title, l.Description, l.ImageUrl, l.ColorCode)).ToListAsync()));

    [HttpGet("lessons/{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var l = await db.Lessons.FindAsync(id);
        if (l is null) return Error(404, "not_found");
        var modes = new List<string>();
        if (await db.LearningContents.AnyAsync(c => c.LessonId == id)) modes.Add("learn");
        if (await db.TestContents.AnyAsync(c => c.LessonId == id)) modes.Add("test");
        return Ok(new { l.Id, l.Title, l.Description, l.ImageUrl, l.ColorCode, modes });
    }

    [HttpGet("lessons/{id:int}/learning-content")]
    public async Task<IActionResult> Content(int id) =>
        Ok(await db.LearningContents.Where(c => c.LessonId == id).OrderBy(c => c.Id).ToListAsync());

    [HttpGet("lessons/{id:int}/test-content")]
    public async Task<IActionResult> Test(int id) =>
        Ok(await db.TestContents.Where(c => c.LessonId == id).OrderBy(c => c.Id).ToListAsync());

    [HttpPost("lessons/{id:int}/complete")]
    public async Task<IActionResult> Complete(int id)
    {
        if (await db.Lessons.FindAsync(id) is null) return Error(404, "not_found");
        var p = await Progress(id);
        p.IsCompleted = true; p.ProgressPct = 100; p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await achievements.EvaluateAsync(UserId);
        var total = await db.Lessons.CountAsync();
        var done = await db.LessonProgresses.CountAsync(x => x.UserId == UserId && x.IsCompleted);
        return Ok(new { progressPercentage = total == 0 ? 0 : Math.Round(done * 100m / total, 2) });
    }

    [HttpPost("lessons/{id:int}/attempts")]
    public async Task<IActionResult> Start(int id)
    {
        if (!await db.TestContents.AnyAsync(c => c.LessonId == id)) return Error(404, "no_test_content");
        var a = new RecitationAttempt { UserId = UserId, LessonId = id, Status = "pending", CreatedAt = DateTime.UtcNow };
        db.RecitationAttempts.Add(a);
        await db.SaveChangesAsync();
        return Ok(new { attemptId = a.Id, a.Status });
    }

    [HttpPost("attempts/{id:int}/recording")]
    [RequestSizeLimit(RecordingStore.MaxBytes + 1024 * 1024)]
    public async Task<IActionResult> Upload(int id, IFormFile file, CancellationToken ct)
    {
        var a = await Owned(id);
        if (a is null) return Error(404, "not_found");
        if (a.Status == "completed") return Error(409, "attempt_completed");
        if (!RecordingStore.IsValid(file)) return Error(400, "invalid_recording");
        a.RecordingUrl = await store.SaveAsync(file, ct);
        a.Status = "pending";
        await db.SaveChangesAsync();
        return Ok(new { attemptId = a.Id, a.Status });
    }

    [HttpPost("attempts/{id:int}/analyze")]
    public async Task<IActionResult> Analyze(int id, CancellationToken ct)
    {
        var a = await Owned(id);
        if (a is null) return Error(404, "not_found");
        if (a.Status == "completed") return Error(409, "attempt_completed");
        var path = await store.LocalPathAsync(a.RecordingUrl, ct);
        if (path is null) return Error(400, "no_recording");
        var test = await db.TestContents.Where(c => c.LessonId == a.LessonId).OrderBy(c => c.Id).FirstOrDefaultAsync();
        if (test is null) return Error(404, "no_test_content");

        AiResult r;
        try { r = await ai.AnalyzeAsync(path, test.ExpectedText, ct); }
        catch (AiUnavailableException e)
        {
            a.Status = "failed";
            await db.SaveChangesAsync();
            return Error(503, e.Message);
        }

        var result = new AnalysisResult { AttemptId = a.Id, Accuracy = r.Accuracy,
            Passed = r.Accuracy >= PassAccuracy, AnalysisDetails = r.Transcript };
        await using var tx = await db.Database.BeginTransactionAsync();
        db.AnalysisResults.Add(result);
        await db.SaveChangesAsync();
        foreach (var e in r.Errors ?? [])
        {
            // الـ IDs جاية من خدمة خارجية، فبنتأكد إنها موجودة
            var word = e.WordId is { } w ? await db.AyahWords.FindAsync(w) : null;
            var lesson = e.LessonId is { } l ? await db.Lessons.FindAsync(l) : null;
            db.PronunciationErrors.Add(new PronunciationError
            {
                ResultId = result.Id, WordId = word?.Id, LessonId = lesson?.Id,
                Word = Text.Cut(e.Word ?? word?.WordText, 50) ?? "", ErrorType = Text.Cut(e.ErrorType, 30) ?? "unknown",
                Expected = Text.Cut(e.Expected, 255), Actual = Text.Cut(e.Actual, 255), Feedback = Text.Cut(e.Feedback, 255),
            });
        }
        a.Status = "completed";
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return await Results(id);
    }

    [HttpGet("attempts/{id:int}/results")]
    public async Task<IActionResult> Results(int id)
    {
        var a = await Owned(id);
        if (a is null) return Error(404, "not_found");
        var r = await db.AnalysisResults.FirstOrDefaultAsync(x => x.AttemptId == id);
        if (r is null) return Ok(new { a.Status });
        var errors = await db.PronunciationErrors.Where(e => e.ResultId == r.Id).ToListAsync();
        return Ok(new { a.Status, r.Accuracy, r.Passed, isCorrect = errors.Count == 0, errors });
    }

    [HttpPost("attempts/{id:int}/submit")]
    public async Task<IActionResult> Submit(int id)
    {
        var a = await Owned(id);
        if (a is null) return Error(404, "not_found");
        var r = await db.AnalysisResults.FirstOrDefaultAsync(x => x.AttemptId == id);
        if (r is null) return Error(409, "not_analyzed");
        var p = await Progress(a.LessonId);
        p.BestAccuracy = Math.Max(p.BestAccuracy ?? 0, r.Accuracy);
        p.ProgressPct = Math.Max(p.ProgressPct, r.Passed ? 100 : r.Accuracy);
        p.IsCompleted |= r.Passed;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await achievements.EvaluateAsync(UserId);
        return Ok(new { r.Accuracy, r.Passed, p.BestAccuracy, p.ProgressPct });
    }

    Task<RecitationAttempt?> Owned(int id) => db.RecitationAttempts.FirstOrDefaultAsync(a => a.Id == id && a.UserId == UserId);

    async Task<LessonProgress> Progress(int lessonId)
    {
        var p = await db.LessonProgresses.FirstOrDefaultAsync(x => x.UserId == UserId && x.LessonId == lessonId);
        if (p is null) db.LessonProgresses.Add(p = new LessonProgress { UserId = UserId, LessonId = lessonId });
        return p;
    }
}

static class Text
{
    public static string? Cut(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
