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

/// <summary>Creates, emails and checks the codes that finish a sign-up or login.</summary>
public class PendingSignIns(
    AppDbContext db, IEmailSender emailSender, TimeProvider time, ILogger<PendingSignIns> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private const int MaxAttempts = 5;

    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    /// <summary>Saves the sign-in and emails its code.</summary>
    public async Task<SendCodeResult> StartAsync(PendingSignIn pending, CancellationToken cancellationToken)
    {
        // Abandoned sign-ups contain personal data, so don't keep them around.
        var yesterday = Now.AddDays(-1);
        await db.PendingSignIns.Where(p => p.ExpiresAt < yesterday).ExecuteDeleteAsync(cancellationToken);

        var (code, hash) = await CreateCodeAsync(pending, cancellationToken);
        pending.CodeHash = hash;
        pending.SentAt = Now;
        pending.ExpiresAt = pending.SentAt + Lifetime;
        db.PendingSignIns.Add(pending);
        await db.SaveChangesAsync(cancellationToken);

        if (await TrySendAsync(pending, code, cancellationToken))
        {
            return SendCodeResult.Sent;
        }

        await db.PendingSignIns.Where(p => p.Id == pending.Id).ExecuteDeleteAsync(cancellationToken);
        return SendCodeResult.Failed;
    }

    /// <summary>Emails a new code, which replaces the old one and gets the full lifetime.</summary>
    public async Task<SendCodeResult> ResendAsync(PendingSignIn pending, CancellationToken cancellationToken)
    {
        var (code, hash) = await CreateCodeAsync(pending, cancellationToken);
        var now = Now;

        // One statement, so that simultaneous requests can't both pass the cooldown.
        var updated = await db.PendingSignIns
            .Where(p => p.Id == pending.Id && p.SentAt <= now - ResendCooldown)
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.CodeHash, hash)
                .SetProperty(p => p.Attempts, 0)
                .SetProperty(p => p.SentAt, now)
                .SetProperty(p => p.ExpiresAt, now + Lifetime), cancellationToken);
        if (updated == 0)
        {
            return SendCodeResult.TooSoon;
        }

        if (await TrySendAsync(pending, code, cancellationToken))
        {
            return SendCodeResult.Sent;
        }

        // The code never arrived, so it shouldn't start a cooldown.
        await db.PendingSignIns.Where(p => p.Id == pending.Id && p.SentAt == now)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.SentAt, now - ResendCooldown), cancellationToken);
        return SendCodeResult.Failed;
    }

    public Task<PendingSignIn?> FindAsync(Guid id)
    {
        var now = Now;
        return db.PendingSignIns.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.ExpiresAt > now);
    }

    /// <summary>Checks the code and, if it is right, uses up the sign-in.</summary>
    public async Task<bool> UseCodeAsync(PendingSignIn pending, string? code)
    {
        // Count the attempt before checking, so that simultaneous guesses can't exceed the limit.
        var counted = await db.PendingSignIns.Where(p => p.Id == pending.Id && p.Attempts < MaxAttempts)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Attempts, p => p.Attempts + 1));
        if (counted == 0)
        {
            return false;
        }

        code = code?.Trim() ?? "";
        if (pending.CodeHash is null)
        {
            await SecretHasher.VerifyDummyAsync(code);
            return false;
        }

        // Comparing the hash again makes the code single-use, and rejects it if it was just replaced.
        return await SecretHasher.VerifyAsync(code, pending.CodeHash)
            && await db.PendingSignIns.Where(p => p.Id == pending.Id && p.CodeHash == pending.CodeHash)
                .ExecuteDeleteAsync() == 1;
    }

    /// <summary>Returns no code if someone signs up with an email that already has an account.</summary>
    private async Task<(string? Code, string? Hash)> CreateCodeAsync(
        PendingSignIn pending, CancellationToken cancellationToken)
    {
        // Created in any case, so the response time doesn't reveal whether the account exists.
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        var hash = await SecretHasher.HashAsync(code);

        var emailTaken = await db.Users.AnyAsync(user => user.Email == pending.Email, cancellationToken);
        return pending.Purpose == SignInPurpose.VerifyEmail && emailTaken ? (null, null) : (code, hash);
    }

    private async Task<bool> TrySendAsync(PendingSignIn pending, string? code, CancellationToken cancellationToken)
    {
        var (subject, html) = code is null ? AuthEmails.AlreadyRegistered() : AuthEmails.Code(pending.Purpose, code);
        try
        {
            await emailSender.SendAsync(pending.Email, subject, html, cancellationToken);
            return true;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(e, "Could not send the email for sign-in {PendingSignInId}", pending.Id);
            return false;
        }
    }
}
