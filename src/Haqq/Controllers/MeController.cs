using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IslamiApi.Data;

namespace IslamiApi.Haqq.Controllers;

public record ProfileRequest(string Name);

[Route("api")]
public class MeController(HaqqDbContext db, AppDbContext app) : LearnerController
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var progress = await db.LessonProgresses.Where(p => p.UserId == UserId).ToListAsync();
        var totalLessons = await db.Lessons.CountAsync();
        var accuracies = await db.AnalysisResults
            .Where(r => db.RecitationAttempts.Any(a => a.Id == r.AttemptId && a.UserId == UserId))
            .Select(r => r.Accuracy).ToListAsync();
        var goals = await db.MemorisationGoals.Where(g => g.UserId == UserId).ToListAsync();
        var achievements = await db.UserAchievements.Where(u => u.UserId == UserId)
            .Select(u => new { u.EarnedAt, name = db.Achievements.First(a => a.Id == u.AchievementId).Name }).ToListAsync();
        var completed = progress.Count(p => p.IsCompleted);
        return Ok(new
        {
            completedLessons = completed,
            overallProgress = totalLessons == 0 ? 0 : Math.Round(completed * 100m / totalLessons, 2),
            averageAccuracy = accuracies.Count == 0 ? (decimal?)null : Math.Round(accuracies.Average(), 2),
            goalCompletionRate = goals.Count == 0 ? 0 : Math.Round(goals.Count(g => g.Status == "completed") * 100m / goals.Count, 2),
            achievements,
        });
    }

    /// <summary>سجل الأخطاء بالتصنيف، والمتكرر = مرتين أو أكتر</summary>
    [HttpGet("mistakes")]
    public async Task<IActionResult> Mistakes()
    {
        var recitation = await db.PronunciationErrors
            .Where(e => db.AnalysisResults.Any(r => r.Id == e.ResultId
                && db.RecitationAttempts.Any(a => a.Id == r.AttemptId && a.UserId == UserId)))
            .Select(e => new { e.ErrorType, e.LessonId, Expected = e.Expected ?? e.Word }).ToListAsync();
        var memorisation = await db.MemoErrors
            .Where(e => db.AttemptAyahs.Any(x => x.Id == e.AttemptAyahId
                && db.MemoAttempts.Any(a => a.Id == x.MemoAttemptId && a.UserId == UserId)))
            .Select(e => new { e.ErrorType, e.LessonId, Expected = e.ExpectedText }).ToListAsync();

        return Ok(recitation.Concat(memorisation).GroupBy(m => m.ErrorType).Select(category => new
        {
            category = category.Key,
            count = category.Count(),
            items = category.GroupBy(m => new { m.Expected, m.LessonId })
                .Select(g => new { g.Key.Expected, g.Key.LessonId, count = g.Count(), recurring = g.Count() > 1 })
                .OrderByDescending(x => x.count),
        }));
    }

    [HttpPut("profile")]
    public async Task<IActionResult> Profile(ProfileRequest req)
    {
        var name = req.Name?.Trim();
        if (name is null || name.Length is < 2 or > 50) return Error(400, "invalid_name");
        var customer = await app.Customers.FindAsync(UserId);
        if (customer is null) return Error(404, "not_found");
        customer.Name = name;
        await app.SaveChangesAsync();
        return Ok(new { customer.Id, customer.Email, customer.Name });
    }
}
