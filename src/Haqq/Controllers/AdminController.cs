using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IslamiApi.Data;
using IslamiApi.DTOs;

namespace IslamiApi.Haqq.Controllers;

public record LessonRequest(string Title, string? Description, string? ImageUrl, string? ColorCode);
public record LearningRequest(string Explanation, string? AnimationUrl, string? AudioUrl, int? Duration);
public record TestRequest(string ExpectedText, string? AudioReferenceUrl);
public record ActiveRequest(bool IsActive);
public record AudioRequest(string AudioUrl, int? Duration);

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "admin")]
public class HaqqAdminController(HaqqDbContext db, AppDbContext app, Microsoft.Extensions.Caching.Distributed.IDistributedCache cache) : ControllerBase
{
    [HttpGet("users")]
    public async Task<IActionResult> Users(string? search, int page = 1)
    {
        var q = app.Customers.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            q = q.Where(c => c.Email.Contains(s) || (c.Name != null && c.Name.ToLower().Contains(s)));
        }
        return Ok(await q.OrderBy(c => c.Id).Skip((Math.Max(page, 1) - 1) * 20).Take(20)
            .Select(c => new { c.Id, c.Email, c.Name, c.IsActive, c.CreatedAt }).ToListAsync());
    }

    [HttpPut("users/{id:int}/active")]
    public async Task<IActionResult> SetActive(int id, ActiveRequest req)
    {
        var c = await app.Customers.FindAsync(id);
        if (c is null) return NotFound(new ErrorResponse("not_found"));
        c.IsActive = req.IsActive;
        if (!req.IsActive)
        {
            var tokens = await app.RefreshTokens.Where(t => t.UserId == id && !t.IsAdmin).ToListAsync();
            tokens.ForEach(t => t.IsRevoked = true);
        }
        await app.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("users/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await app.Customers.FindAsync(id);
        if (c is null) return NotFound(new ErrorResponse("not_found"));
        app.RefreshTokens.RemoveRange(await app.RefreshTokens.Where(t => t.UserId == id && !t.IsAdmin).ToListAsync());
        app.Customers.Remove(c);   // بيانات haqq بتتمسح بالـ cascade
        await app.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("lessons")]
    public async Task<IActionResult> AddLesson(LessonRequest req)
    {
        var adminId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")!.Value);
        var l = new Lesson { AdminId = adminId };
        if (!Apply(l, req)) return BadRequest(new ErrorResponse("invalid_content"));
        db.Lessons.Add(l);
        await db.SaveChangesAsync();
        await cache.TryRemoveAsync("haqq:lessons");
        return Ok(l);
    }

    [HttpPut("lessons/{id:int}")]
    public async Task<IActionResult> EditLesson(int id, LessonRequest req)
    {
        var l = await db.Lessons.FindAsync(id);
        if (l is null) return NotFound(new ErrorResponse("not_found"));
        if (!Apply(l, req)) return BadRequest(new ErrorResponse("invalid_content"));
        await db.SaveChangesAsync();
        await cache.TryRemoveAsync("haqq:lessons");
        return Ok(l);
    }

    [HttpDelete("lessons/{id:int}")]
    public async Task<IActionResult> DeleteLesson(int id)
    {
        var l = await db.Lessons.FindAsync(id);
        if (l is null) return NotFound(new ErrorResponse("not_found"));
        // مسح الليسون بيمسح تلوين التجويد وتقدم المتعلمين
        db.Lessons.Remove(l);
        await db.SaveChangesAsync();
        await cache.TryRemoveAsync("haqq:lessons");
        return NoContent();
    }

    [HttpPut("lessons/{id:int}/learning-content")]
    public async Task<IActionResult> Learning(int id, LearningRequest req)
    {
        if (await db.Lessons.FindAsync(id) is null) return NotFound(new ErrorResponse("not_found"));
        if (string.IsNullOrWhiteSpace(req.Explanation) || req.Duration <= 0) return BadRequest(new ErrorResponse("invalid_content"));
        var c = await db.LearningContents.FirstOrDefaultAsync(x => x.LessonId == id);
        if (c is null) db.LearningContents.Add(c = new LearningContent { LessonId = id });
        c.Explanation = req.Explanation; c.AnimationUrl = req.AnimationUrl; c.AudioUrl = req.AudioUrl; c.Duration = req.Duration;
        await db.SaveChangesAsync();
        return Ok(c);
    }

    [HttpPut("lessons/{id:int}/test-content")]
    public async Task<IActionResult> Test(int id, TestRequest req)
    {
        if (await db.Lessons.FindAsync(id) is null) return NotFound(new ErrorResponse("not_found"));
        if (string.IsNullOrWhiteSpace(req.ExpectedText)) return BadRequest(new ErrorResponse("invalid_content"));
        var c = await db.TestContents.FirstOrDefaultAsync(x => x.LessonId == id);
        if (c is null) db.TestContents.Add(c = new TestContent { LessonId = id });
        c.ExpectedText = req.ExpectedText; c.AudioReferenceUrl = req.AudioReferenceUrl;
        await db.SaveChangesAsync();
        return Ok(c);
    }

    [HttpPut("ayahs/{ayahId:int}/audio/{reciterId:int}")]
    public async Task<IActionResult> Audio(int ayahId, int reciterId, AudioRequest req)
    {
        if (await db.Ayahs.FindAsync(ayahId) is null || await db.Reciters.FindAsync(reciterId) is null)
            return NotFound(new ErrorResponse("not_found"));
        if (!IsUrl(req.AudioUrl) || req.Duration <= 0) return BadRequest(new ErrorResponse("invalid_content"));
        var a = await db.AyahAudios.FirstOrDefaultAsync(x => x.AyahId == ayahId && x.ReciterId == reciterId);
        if (a is null) db.AyahAudios.Add(a = new AyahAudio { AyahId = ayahId, ReciterId = reciterId });
        a.AudioUrl = req.AudioUrl; a.Duration = req.Duration;
        await db.SaveChangesAsync();
        return Ok(a);
    }

    static bool IsUrl(string? s) => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && s!.Length <= 255;

    static bool Apply(Lesson l, LessonRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Title) || r.Title.Length > 100 || r.Description?.Length > 255
            || (r.ImageUrl is not null && !IsUrl(r.ImageUrl))
            || (r.ColorCode is not null && !System.Text.RegularExpressions.Regex.IsMatch(r.ColorCode, "^#[0-9A-Fa-f]{6}$")))
            return false;
        l.Title = r.Title.Trim(); l.Description = r.Description; l.ImageUrl = r.ImageUrl; l.ColorCode = r.ColorCode;
        return true;
    }
}
