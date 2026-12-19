using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IslamiApi.Haqq.Controllers;

[Route("api/quran")]
public class QuranController(HaqqDbContext db, Microsoft.Extensions.Caching.Distributed.IDistributedCache cache) : LearnerController
{
    [HttpGet("surahs")]
    public async Task<IActionResult> Surahs() => Ok(await cache.GetOrCreateAsync("haqq:surahs", TimeSpan.FromHours(1),
        () => db.Surahs.OrderBy(s => s.Number).ToListAsync()));

    [HttpGet("reciters")]
    public async Task<IActionResult> Reciters() => Ok(await cache.GetOrCreateAsync("haqq:reciters", TimeSpan.FromHours(1),
        () => db.Reciters.OrderBy(r => r.Id).ToListAsync()));

    [HttpGet("surahs/{surahId:int}/ayahs")]
    public async Task<IActionResult> Ayahs(int surahId)
    {
        var ayahs = await db.Ayahs.Where(a => a.SurahId == surahId).OrderBy(a => a.Number).ToListAsync();
        if (ayahs.Count == 0) return Error(404, "content_unavailable");
        var ayahIds = ayahs.Select(a => a.Id).ToList();
        var words = await db.AyahWords.Where(w => ayahIds.Contains(w.AyahId)).OrderBy(w => w.WordOrder).ToListAsync();
        var wordIds = words.Select(w => w.Id).ToList();
        var links = await db.AyahWordLessons.Where(l => wordIds.Contains(l.WordId)).ToListAsync();
        var spans = await db.TajweedSpans.Where(s => wordIds.Contains(s.WordId)).ToListAsync();
        var lessons = (await db.Lessons.ToListAsync()).ToDictionary(l => l.Id);
        var byWord = links.ToLookup(l => l.WordId);
        var spansByWord = spans.ToLookup(s => s.WordId);
        var byAyah = words.ToLookup(w => w.AyahId);

        return Ok(ayahs.Select(a => new
        {
            a.Id, a.Number, a.Text, a.PageNumber,
            words = byAyah[a.Id].Select(w => new
            {
                w.Id, w.WordText, w.WordOrder,
                rules = byWord[w.Id].Select(l => new
                {
                    lessonId = l.LessonId,
                    title = lessons[l.LessonId].Title,
                    color = lessons[l.LessonId].ColorCode,
                    spans = spansByWord[w.Id].Where(s => s.LessonId == l.LessonId).Select(s => new { s.StartChar, s.EndChar }),
                }),
            }),
        }));
    }

    [HttpGet("ayahs/{ayahId:int}")]
    public async Task<IActionResult> Ayah(int ayahId)
    {
        var a = await db.Ayahs.FindAsync(ayahId);
        if (a is null) return Error(404, "not_found");
        var s = await db.Surahs.FindAsync(a.SurahId);
        return Ok(new { a.Id, a.Number, a.Text, a.PageNumber, surah = s });
    }

    [HttpGet("ayahs/{ayahId:int}/audio")]
    public async Task<IActionResult> Audio(int ayahId, [FromQuery] int reciterId = 1)
    {
        var audio = await db.AyahAudios.FirstOrDefaultAsync(x => x.AyahId == ayahId && x.ReciterId == reciterId);
        return audio is null ? Error(404, "audio_unavailable") : Ok(new { audio.AudioUrl, audio.Duration });
    }
}
