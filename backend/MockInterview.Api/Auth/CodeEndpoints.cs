using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using Npgsql;

namespace MockInterview.Api.Auth;

public record CodeChallenge(bool CodeRequired, string Purpose, string MaskedEmail);

public record VerifyCodeRequest(string? Code, bool RememberDevice = false);

/// <summary>The second step of signing up and of logging in with a password: entering the emailed code.</summary>
public static class CodeEndpoints
{
    /// <summary>The cookie scheme that remembers which sign-up or login a browser started.</summary>
    public const string PendingScheme = "Pending";

    public static void MapCodeEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/code/verify", Verify).RequireRateLimiting(AuthRateLimit.Policy);
        auth.MapPost("/code/resend", Resend).RequireRateLimiting(AuthRateLimit.Policy);
        auth.MapPost("/devices/forget", ForgetDevices).RequireAuthorization();
    }

    /// <summary>Emails a code and answers that it is needed.</summary>
    public static async Task<IResult> Challenge(PendingSignIn pending, PendingSignIns pendingSignIns, HttpContext context)
    {
        var result = await pendingSignIns.StartAsync(pending, context.RequestAborted);
        if (result != SendCodeResult.Sent)
        {
            return SendError(result);
        }

        await SetPendingCookie(pending.Id, context);
        return Results.Ok(new CodeChallenge(true, pending.Purpose.ToApiName(), MaskEmail(pending.Email)));
    }

    private static async Task<IResult> Verify(
        VerifyCodeRequest request, PendingSignIns pendingSignIns, RememberedDevices devices, AppDbContext db,
        TimeProvider time, HttpContext context)
    {
        if (await GetPending(pendingSignIns, context) is not { } pending)
        {
            return Expired();
        }

        if (!await pendingSignIns.UseCodeAsync(pending, request.Code))
        {
            return ApiResults.Error(
                "That code isn't right, or it has expired.", StatusCodes.Status401Unauthorized);
        }

        await context.SignOutAsync(PendingScheme);
        return pending.Purpose == SignInPurpose.VerifyEmail
            ? await CreateAccount(pending, db, time, context)
            : await FinishLogin(pending, request.RememberDevice, devices, db, time, context);
    }

    private static async Task<IResult> CreateAccount(
        PendingSignIn pending, AppDbContext db, TimeProvider time, HttpContext context)
    {
        var user = new User
        {
            Email = pending.Email,
            Name = pending.Name!,
            PasswordHash = pending.PasswordHash,
            CreatedAt = time.GetUtcNow().UtcDateTime,
        };
        db.Users.Add(user);
        try
        {
            return await AuthEndpoints.StartSession(user, db, time, context);
        }
        // The account was created since the code was sent, e.g. with Google. The right code proves that the
        // email belongs to this person, so they may know about it.
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return AuthEndpoints.EmailTaken();
        }
    }

    private static async Task<IResult> FinishLogin(
        PendingSignIn pending, bool rememberDevice, RememberedDevices devices, AppDbContext db, TimeProvider time,
        HttpContext context)
    {
        var user = await db.Users.FindAsync(pending.UserId);
        if (user is null)
        {
            return Expired();
        }

        if (rememberDevice)
        {
            await devices.RememberAsync(user.Id, context.Response);
        }

        return await AuthEndpoints.StartSession(user, db, time, context);
    }

    private static async Task<IResult> Resend(PendingSignIns pendingSignIns, HttpContext context)
    {
        if (await GetPending(pendingSignIns, context) is not { } pending)
        {
            return Expired();
        }

        var result = await pendingSignIns.ResendAsync(pending, context.RequestAborted);
        if (result != SendCodeResult.Sent)
        {
            return SendError(result);
        }

        await SetPendingCookie(pending.Id, context); // lasts as long as the new code
        return Results.NoContent();
    }

    private static async Task<IResult> ForgetDevices(
        ClaimsPrincipal principal, RememberedDevices devices, HttpContext context)
    {
        await devices.ForgetAllAsync(principal.GetUserId());
        RememberedDevices.DeleteCookie(context.Response);
        return Results.NoContent();
    }

    private static Task SetPendingCookie(Guid pendingId, HttpContext context) => context.SignInAsync(
        PendingScheme, AuthEndpoints.CreatePrincipal(pendingId, PendingScheme),
        new AuthenticationProperties { IsPersistent = true });

    private static async Task<PendingSignIn?> GetPending(PendingSignIns pendingSignIns, HttpContext context)
    {
        var cookie = await context.AuthenticateAsync(PendingScheme);
        return cookie.Succeeded ? await pendingSignIns.FindAsync(cookie.Principal.GetUserId()) : null;
    }

    private static string MaskEmail(string email) => $"{email[0]}***{email[email.LastIndexOf('@')..]}";

    private static IResult Expired() => ApiResults.Error(
        "That code expired. Please start again.", StatusCodes.Status410Gone);

    private static IResult SendError(SendCodeResult result) => result == SendCodeResult.TooSoon
        ? ApiResults.Error("Please wait a minute before asking for another code.", StatusCodes.Status429TooManyRequests)
        : ApiResults.Error("We couldn't send the email. Please try again.", StatusCodes.Status503ServiceUnavailable);
}
