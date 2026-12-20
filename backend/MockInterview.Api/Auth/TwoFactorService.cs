using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using MockInterview.Api.Email;

namespace MockInterview.Api.Auth;

public enum SendCodeResult
{
    Sent,
    TooSoon,
    Failed,
}

/// <summary>Creates, emails and checks two-step verification codes and backup codes.</summary>
public class TwoFactorService(
    AppDbContext db, IEmailSender emailSender, TimeProvider time, ILogger<TwoFactorService> logger)
{
    private const int MaxAttempts = 5;
    private const int BackupCodeCount = 10;
    private const string BackupCodeAlphabet = "abcdefghjkmnpqrstuvwxyz23456789"; // without look-alikes: i, l, o, 0, 1

    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Emails a new code, which replaces the previous one for this purpose.</summary>
    /// <param name="cooldown">How long ago the previous code must have been sent.</param>
    public async Task<SendCodeResult> SendCodeAsync(
        User user, EmailCodePurpose purpose, TimeSpan cooldown, CancellationToken cancellationToken)
    {
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        var hash = await SecretHasher.HashAsync(code);
        var now = time.GetUtcNow().UtcDateTime;
        var purposeName = purpose.ToString();

        // One statement, so that simultaneous requests can't both pass the cooldown.
        var saved = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "EmailCodes" ("UserId", "Purpose", "CodeHash", "Attempts", "SentAt", "ExpiresAt")
            VALUES ({user.Id}, {purposeName}, {hash}, 0, {now}, {now + CodeLifetime})
            ON CONFLICT ("UserId", "Purpose") DO UPDATE SET
                "CodeHash" = EXCLUDED."CodeHash", "Attempts" = 0,
                "SentAt" = EXCLUDED."SentAt", "ExpiresAt" = EXCLUDED."ExpiresAt"
            WHERE "EmailCodes"."SentAt" <= {now - cooldown}
            """, cancellationToken);
        if (saved == 0)
        {
            return SendCodeResult.TooSoon;
        }

        try
        {
            await emailSender.SendAsync(user.Email, CodeEmail.Subject, CodeEmail.Html(code), cancellationToken);
            return SendCodeResult.Sent;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(e, "Could not send a verification code to user {UserId}", user.Id);

            // The code never arrived, so it shouldn't start a cooldown.
            await db.EmailCodes.Where(c => c.UserId == user.Id && c.CodeHash == hash)
                .ExecuteDeleteAsync(cancellationToken);
            return SendCodeResult.Failed;
        }
    }

    /// <summary>Checks an emailed code and, if it is right, uses it up.</summary>
    public async Task<bool> UseCodeAsync(Guid userId, EmailCodePurpose purpose, string? code)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var active = db.EmailCodes.Where(c => c.UserId == userId && c.Purpose == purpose && c.ExpiresAt > now);

        // Count the attempt before checking, so that simultaneous guesses can't exceed the limit.
        var counted = await active.Where(c => c.Attempts < MaxAttempts)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Attempts, c => c.Attempts + 1));
        if (counted == 0)
        {
            return false;
        }

        var hash = await active.Select(c => c.CodeHash).SingleOrDefaultAsync();
        return hash is not null
            && await SecretHasher.VerifyAsync(code?.Trim() ?? "", hash)
            && await active.Where(c => c.CodeHash == hash).ExecuteDeleteAsync() == 1;
    }

    /// <summary>Checks a backup code and, if it is right, uses it up.</summary>
    public async Task<bool> UseBackupCodeAsync(Guid userId, string backupCode)
    {
        var normalized = NormalizeBackupCode(backupCode);
        foreach (var stored in await db.BackupCodes.AsNoTracking().Where(c => c.UserId == userId).ToListAsync())
        {
            if (await SecretHasher.VerifyAsync(normalized, stored.CodeHash))
            {
                return await db.BackupCodes.Where(c => c.Id == stored.Id).ExecuteDeleteAsync() == 1;
            }
        }

        return false;
    }

    /// <summary>Turns two-step verification on and returns the new backup codes, which can't be read again.</summary>
    public async Task<string[]> EnableAsync(User user)
    {
        var codes = new string[BackupCodeCount];
        var entities = new List<BackupCode>();
        for (var i = 0; i < codes.Length; i++)
        {
            var code = RandomNumberGenerator.GetString(BackupCodeAlphabet, 8);
            codes[i] = $"{code[..4]}-{code[4..]}";
            entities.Add(new BackupCode { UserId = user.Id, CodeHash = await SecretHasher.HashAsync(code) });
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.BackupCodes.Where(c => c.UserId == user.Id).ExecuteDeleteAsync();
        db.BackupCodes.AddRange(entities);
        user.TwoFactorEnabled = true;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return codes;
    }

    public async Task DisableAsync(User user)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.BackupCodes.Where(c => c.UserId == user.Id).ExecuteDeleteAsync();
        await db.EmailCodes.Where(c => c.UserId == user.Id).ExecuteDeleteAsync();
        user.TwoFactorEnabled = false;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static string NormalizeBackupCode(string code) =>
        code.Replace("-", "").Replace(" ", "").Trim().ToLowerInvariant();
}
