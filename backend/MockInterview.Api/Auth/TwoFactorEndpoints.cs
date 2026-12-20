using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using MockInterview.Api.Data;

namespace MockInterview.Api.Auth;

public record VerifyRequest(string? Code, string? BackupCode);

public record ConfirmRequest(string? Code);

public record DisableRequest(string? Password);

public record BackupCodesResponse(string[] BackupCodes);

public static class TwoFactorEndpoints
{
    /// <summary>The cookie scheme for someone who entered the right password but not yet the code.</summary>
    public const string PendingScheme = "TwoFactorPending";

    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);

    public static void MapTwoFactorEndpoints(this WebApplication app)
    {
        var twoFactor = app.MapGroup("/api/auth/2fa");
        twoFactor.MapPost("/verify", Verify).RequireRateLimiting(AuthRateLimit.Policy);
        twoFactor.MapPost("/resend", Resend);

        // Not only the sign-in endpoints: "start" sends email and "disable" checks a password.
        twoFactor.MapPost("/email/start", Start).RequireAuthorization().RequireRateLimiting(AuthRateLimit.Policy);
        twoFactor.MapPost("/email/confirm", Confirm).RequireAuthorization();
        twoFactor.MapPost("/disable", Disable).RequireAuthorization().RequireRateLimiting(AuthRateLimit.Policy);
    }

    /// <summary>The first step of signing in: emails a code and remembers who is signing in.</summary>
    public static async Task<IResult> Challenge(
        User user, TwoFactorService twoFactor, HttpContext context)
    {
        var result = await twoFactor.SendCodeAsync(
            user, EmailCodePurpose.Login, cooldown: TimeSpan.Zero, context.RequestAborted);
        if (result != SendCodeResult.Sent)
        {
            return SendError(result);
        }

        await context.SignInAsync(PendingScheme, AuthEndpoints.CreatePrincipal(user, PendingScheme),
            new AuthenticationProperties { IsPersistent = true });
        return Results.Ok(new TwoFactorChallenge(true, MaskEmail(user.Email)));
    }

    private static async Task<IResult> Verify(
        VerifyRequest request, TwoFactorService twoFactor, AppDbContext db, TimeProvider time, HttpContext context)
    {
        if (await GetPendingUser(db, context) is not { } user)
        {
            return PendingExpired();
        }

        var valid = string.IsNullOrWhiteSpace(request.BackupCode)
            ? await twoFactor.UseCodeAsync(user.Id, EmailCodePurpose.Login, request.Code)
            : await twoFactor.UseBackupCodeAsync(user.Id, request.BackupCode);
        if (!valid)
        {
            return WrongCode();
        }

        await context.SignOutAsync(PendingScheme);
        return await AuthEndpoints.StartSession(user, db, time, context);
    }

    private static async Task<IResult> Resend(TwoFactorService twoFactor, AppDbContext db, HttpContext context)
    {
        if (await GetPendingUser(db, context) is not { } user)
        {
            return PendingExpired();
        }

        var result = await twoFactor.SendCodeAsync(
            user, EmailCodePurpose.Login, ResendCooldown, context.RequestAborted);
        return result == SendCodeResult.Sent ? Results.NoContent() : SendError(result);
    }

    private static async Task<IResult> Start(
        ClaimsPrincipal principal, TwoFactorService twoFactor, AppDbContext db, CancellationToken cancellationToken)
    {
        var user = await db.Users.FindAsync([principal.GetUserId()], cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (user.PasswordHash is null)
        {
            return ApiResults.Error(
                "Two-step verification needs an account with a password.", StatusCodes.Status400BadRequest);
        }

        if (user.TwoFactorEnabled)
        {
            return AlreadyEnabled();
        }

        var result = await twoFactor.SendCodeAsync(
            user, EmailCodePurpose.EnableTwoFactor, cooldown: TimeSpan.Zero, cancellationToken);
        return result == SendCodeResult.Sent ? Results.NoContent() : SendError(result);
    }

    private static async Task<IResult> Confirm(
        ConfirmRequest request, ClaimsPrincipal principal, TwoFactorService twoFactor, AppDbContext db)
    {
        var user = await db.Users.FindAsync(principal.GetUserId());
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (user.TwoFactorEnabled)
        {
            return AlreadyEnabled();
        }

        return await twoFactor.UseCodeAsync(user.Id, EmailCodePurpose.EnableTwoFactor, request.Code)
            ? Results.Ok(new BackupCodesResponse(await twoFactor.EnableAsync(user)))
            : WrongCode();
    }

    private static async Task<IResult> Disable(
        DisableRequest request, ClaimsPrincipal principal, TwoFactorService twoFactor, AppDbContext db)
    {
        var user = await db.Users.FindAsync(principal.GetUserId());
        if (user?.PasswordHash is null || !await SecretHasher.VerifyAsync(request.Password ?? "", user.PasswordHash))
        {
            return ApiResults.Error("That password isn't right.", StatusCodes.Status401Unauthorized);
        }

        await twoFactor.DisableAsync(user);
        return Results.NoContent();
    }

    private static async Task<User?> GetPendingUser(AppDbContext db, HttpContext context)
    {
        var pending = await context.AuthenticateAsync(PendingScheme);
        var user = pending.Succeeded ? await db.Users.FindAsync(pending.Principal.GetUserId()) : null;

        // Two-step verification may have been turned off in another session since.
        return user?.TwoFactorEnabled == true ? user : null;
    }

    private static string MaskEmail(string email) => $"{email[0]}***{email[email.LastIndexOf('@')..]}";

    private static IResult WrongCode() => ApiResults.Error(
        "That code isn't right, or it has expired.", StatusCodes.Status401Unauthorized);

    private static IResult PendingExpired() => ApiResults.Error(
        "That sign-in expired. Please log in again.", StatusCodes.Status410Gone);

    private static IResult AlreadyEnabled() => ApiResults.Error(
        "Two-step verification is already on.", StatusCodes.Status409Conflict);

    private static IResult SendError(SendCodeResult result) => result == SendCodeResult.TooSoon
        ? ApiResults.Error("Please wait a minute before asking for another code.", StatusCodes.Status429TooManyRequests)
        : ApiResults.Error("We couldn't send the email. Please try again.", StatusCodes.Status503ServiceUnavailable);
}
