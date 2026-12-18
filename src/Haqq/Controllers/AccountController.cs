using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using IslamiApi.Data;
using IslamiApi.DTOs;
using IslamiApi.Models;
using IslamiApi.Services;

namespace IslamiApi.Haqq.Controllers;

public record ForgotRequest(string Email);
public record ResetRequest(string Email, string Code, string NewPassword);
public record LinkRequest(string Code, string DeviceName);

[Route("api")]
public class AccountController(HaqqDbContext db, AppDbContext app, EmailSender email, IConfiguration config) : LearnerController
{
    [AllowAnonymous, EnableRateLimiting("codes"), HttpPost("auth/forgot-password")]
    public async Task<IActionResult> Forgot(ForgotRequest req)
    {
        if (!email.IsAvailable) return Error(503, "email_not_configured");
        var address = req.Email.Trim().ToLower();
        if (await app.Customers.AnyAsync(c => c.Email == address && c.IsActive))
        {
            var code = Codes.New(8);
            var row = await db.ResetCodes.FirstOrDefaultAsync(r => r.Email == address);
            if (row is null) db.ResetCodes.Add(row = new ResetCode { Email = address });
            row.CodeHash = Codes.Hash(code); row.ExpiresAt = DateTime.UtcNow.AddMinutes(10); row.Attempts = 0;
            await db.SaveChangesAsync();
            await email.SendAsync(address, "Password reset code", $"Your code is {code}. It expires in 10 minutes.");
        }
        return Ok(new MessageResponse("code_sent_if_account_exists"));
    }

    [AllowAnonymous, EnableRateLimiting("codes"), HttpPost("auth/reset-password")]
    public async Task<IActionResult> Reset(ResetRequest req)
    {
        var address = req.Email.Trim().ToLower();
        var p = req.NewPassword;
        if (p.Length < 8 || !p.Any(char.IsLetter) || !p.Any(char.IsDigit)) return Error(400, "weak_password");
        var row = await db.ResetCodes.FirstOrDefaultAsync(r => r.Email == address);
        if (row is null || row.ExpiresAt < DateTime.UtcNow || row.Attempts >= 5) return Error(400, "invalid_code");
        if (row.CodeHash != Codes.Hash(req.Code))
        {
            row.Attempts++;
            await db.SaveChangesAsync();
            return Error(400, "invalid_code");
        }
        var customer = await app.Customers.FirstOrDefaultAsync(c => c.Email == address && c.IsActive);
        if (customer is null) return Error(400, "invalid_code");
        customer.PasswordHash = PasswordHelper.HashPassword(p);
        var tokens = await app.RefreshTokens.Where(t => t.UserId == customer.Id && !t.IsAdmin).ToListAsync();
        tokens.ForEach(t => t.IsRevoked = true);
        await app.SaveChangesAsync();
        db.ResetCodes.Remove(row);
        await db.SaveChangesAsync();
        return Ok(new MessageResponse("password_changed"));
    }

    [HttpPost("devices/link-code")]
    public async Task<IActionResult> LinkCode()
    {
        db.LinkCodes.RemoveRange(await db.LinkCodes.Where(c => c.UserId == UserId).ToListAsync());
        var code = Codes.New(8);
        var row = new LinkCode { UserId = UserId, CodeHash = Codes.Hash(code), ExpiresAt = DateTime.UtcNow.AddMinutes(5) };
        db.LinkCodes.Add(row);
        await db.SaveChangesAsync();
        return Ok(new { code, row.ExpiresAt });
    }

    [AllowAnonymous, EnableRateLimiting("codes"), HttpPost("devices/link")]
    public async Task<IActionResult> Link(LinkRequest req)
    {
        var name = req.DeviceName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 50) return Error(400, "invalid_device_name");
        var hash = Codes.Hash(req.Code);
        var row = await db.LinkCodes.FirstOrDefaultAsync(c => c.CodeHash == hash);
        var customer = row is null || row.ExpiresAt < DateTime.UtcNow ? null : await app.Customers.FindAsync(row.UserId);
        if (customer is null || !customer.IsActive) return Error(400, "invalid_or_expired_code");

        db.LinkCodes.Remove(row!);
        db.Devices.Add(new Device { UserId = customer.Id, DeviceName = name, LinkedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var secret = config["Jwt:Secret"] ?? "change_this_super_secret_key_in_production_min_32_chars";
        var refresh = JwtHelper.GenerateRefreshToken();
        app.RefreshTokens.Add(new RefreshToken { UserId = customer.Id, Token = refresh,
            ExpiresAt = JwtHelper.RefreshTokenExpiry, CreatedAt = DateTime.UtcNow });
        await app.SaveChangesAsync();
        return Ok(new LoginResponse(JwtHelper.GenerateAccessToken(customer.Id, customer.Email, "customer", secret), refresh, "customer"));
    }

    [HttpGet("devices")]
    public async Task<IActionResult> Devices() => Ok(await db.Devices.Where(d => d.UserId == UserId).ToListAsync());
}
