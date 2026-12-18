using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace IslamiApi.Haqq;

public static class HaqqSetup
{
    public static void AddHaqq(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<HaqqDbContext>(o => o.UseNpgsql(connectionString));
        services.AddHttpClient<ISpeechAnalyzer, HttpSpeechAnalyzer>(c => c.Timeout = TimeSpan.FromSeconds(90));
        services.AddSingleton<RecordingStore>();
        services.AddSingleton<EmailSender>();
        services.AddScoped<AchievementService>();
        services.AddHostedService<DailyJob>();
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("codes", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
        });
    }
}
