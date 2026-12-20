using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

namespace MockInterview.Api.Auth;

/// <summary>Browsers that don't need an emailed code to log in. Each has a random token in a cookie.</summary>
public class RememberedDevices(AppDbContext db, TimeProvider time)
{
    private const string CookieName = "device";

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task RememberAsync(Guid userId, HttpResponse response)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var now = Now;
        await db.RememberedDevices.Where(d => d.UserId == userId && d.ExpiresAt <= now).ExecuteDeleteAsync();
        db.RememberedDevices.Add(
            new RememberedDevice { UserId = userId, TokenHash = Hash(token), ExpiresAt = now + Lifetime });
        await db.SaveChangesAsync();

        response.Cookies.Append(CookieName, token, CookieOptions(Lifetime));
    }

    public async Task<bool> IsRememberedAsync(Guid userId, HttpRequest request)
    {
        if (!request.Cookies.TryGetValue(CookieName, out var token))
        {
            return false;
        }

        var hash = Hash(token);
        var now = Now;
        return await db.RememberedDevices.AnyAsync(
            d => d.UserId == userId && d.TokenHash == hash && d.ExpiresAt > now);
    }

    /// <summary>Must also be called whenever a user's password changes.</summary>
    public Task ForgetAllAsync(Guid userId) =>
        db.RememberedDevices.Where(d => d.UserId == userId).ExecuteDeleteAsync();

    public static void DeleteCookie(HttpResponse response) =>
        response.Cookies.Delete(CookieName, CookieOptions(lifetime: null));

    // A fast hash is enough here: unlike a password or a 6-digit code, 256 random bits can't be guessed.
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static CookieOptions CookieOptions(TimeSpan? lifetime) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        MaxAge = lifetime,
    };
}
