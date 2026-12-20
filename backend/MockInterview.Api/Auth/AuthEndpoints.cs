using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

namespace MockInterview.Api.Auth;

public record GoogleLoginRequest(string? IdToken);

public record RegisterRequest(string? Name, string? Email, string? Password);

public record LoginRequest(string? Email, string? Password);

public record UserResponse(
    Guid Id, string Email, string Name, string? PictureUrl, bool HasPassword, bool HasGoogle);

public static class AuthEndpoints
{
    private const int MaxNameLength = 100;
    private const int MaxEmailLength = 254;
    private const int MinPasswordLength = 8;
    private const int MaxPasswordLength = 128;

    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/register", Register).RequireRateLimiting(AuthRateLimit.Policy);
        auth.MapPost("/login", Login).RequireRateLimiting(AuthRateLimit.Policy);
        auth.MapPost("/google", LoginWithGoogle);
        auth.MapGet("/me", GetCurrentUser).RequireAuthorization();
        auth.MapPost("/logout", Logout);
    }

    public static ClaimsPrincipal CreatePrincipal(Guid id, string scheme) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], scheme));

    /// <summary>Saves the user with a new login time, sets the session cookie and returns the user.</summary>
    public static async Task<IResult> StartSession(User user, AppDbContext db, TimeProvider time, HttpContext context)
    {
        user.LastLoginAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync();

        const string scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        await context.SignInAsync(
            scheme, CreatePrincipal(user.Id, scheme), new AuthenticationProperties { IsPersistent = true });
        return Results.Ok(ToResponse(user));
    }

    public static IResult EmailTaken() => ApiResults.Error(
        "An account with this email already exists. Log in instead.", StatusCodes.Status409Conflict);

    // The account is created once the emailed code is entered. If the email already has one, the owner is told by
    // email, and the response is the same: otherwise anyone could find out who has an account.
    private static async Task<IResult> Register(
        RegisterRequest request, PendingSignIns pendingSignIns, HttpContext context)
    {
        var name = request.Name?.Trim() ?? "";
        var email = NormalizeEmail(request.Email);
        var password = request.Password ?? "";

        if (name.Length is 0 or > MaxNameLength)
        {
            return Invalid($"Enter a name of up to {MaxNameLength} characters.");
        }

        if (!IsValidEmail(email))
        {
            return Invalid("Enter a valid email address.");
        }

        if (password.Length is < MinPasswordLength or > MaxPasswordLength)
        {
            return Invalid($"The password must be {MinPasswordLength} to {MaxPasswordLength} characters long.");
        }

        var pending = new PendingSignIn
        {
            Purpose = SignInPurpose.VerifyEmail,
            Email = email,
            Name = name,
            PasswordHash = await SecretHasher.HashAsync(password),
        };
        return await CodeEndpoints.Challenge(pending, pendingSignIns, context);
    }

    private static async Task<IResult> Login(
        LoginRequest request, PendingSignIns pendingSignIns, RememberedDevices devices, AppDbContext db,
        TimeProvider time, HttpContext context)
    {
        var email = NormalizeEmail(request.Email);
        var password = request.Password ?? "";
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);

        if (user?.PasswordHash is null)
        {
            await SecretHasher.VerifyDummyAsync(password);
            return WrongCredentials();
        }

        if (!await SecretHasher.VerifyAsync(password, user.PasswordHash))
        {
            return WrongCredentials();
        }

        if (await devices.IsRememberedAsync(user.Id, context.Request))
        {
            return await StartSession(user, db, time, context);
        }

        var pending = new PendingSignIn { Purpose = SignInPurpose.Login, Email = user.Email, UserId = user.Id };
        return await CodeEndpoints.Challenge(pending, pendingSignIns, context);
    }

    private static async Task<IResult> LoginWithGoogle(
        GoogleLoginRequest request, IGoogleTokenVerifier verifier, AppDbContext db, TimeProvider time,
        HttpContext context)
    {
        var payload = string.IsNullOrEmpty(request.IdToken) ? null : await verifier.VerifyAsync(request.IdToken);
        if (payload is null)
        {
            return Results.Unauthorized();
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.GoogleSubjectId == payload.Subject);
        if (user is null)
        {
            // Accounts are matched by email, so every account's email has to be verified.
            if (!payload.EmailVerified)
            {
                return ApiResults.Error("Google hasn't verified your email address.", StatusCodes.Status403Forbidden);
            }

            var email = NormalizeEmail(payload.Email);
            user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
            if (user is null)
            {
                user = new User
                {
                    Email = email,
                    Name = payload.Name ?? email,
                    CreatedAt = time.GetUtcNow().UtcDateTime,
                };
                db.Users.Add(user);
            }
            // An account keeps the Google account it has.
            else if (user.GoogleSubjectId is not null)
            {
                return EmailTaken();
            }

            user.GoogleSubjectId = payload.Subject;
            user.PictureUrl ??= payload.Picture;
        }

        return await StartSession(user, db, time, context);
    }

    private static async Task<IResult> GetCurrentUser(ClaimsPrincipal principal, AppDbContext db)
    {
        var user = await db.Users.FindAsync(principal.GetUserId());

        // The session can outlive the user, e.g. after the database is reset.
        return user is null ? Results.Unauthorized() : Results.Ok(ToResponse(user));
    }

    // Sets the status directly: a handler taking only HttpContext is a RequestDelegate, whose result is ignored.
    private static async Task Logout(HttpContext context)
    {
        await context.SignOutAsync();
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    private static string NormalizeEmail(string? email) => email?.Trim().ToLowerInvariant() ?? "";

    private static bool IsValidEmail(string email) =>
        email.Length <= MaxEmailLength
        && !email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
        && MailAddress.TryCreate(email, out var address)
        && address.Address == email // not "Name <email>"
        && address.Host.Contains('.');

    private static IResult Invalid(string message) => ApiResults.Error(message, StatusCodes.Status400BadRequest);

    private static IResult WrongCredentials() => ApiResults.Error(
        "That email and password don't match.", StatusCodes.Status401Unauthorized);

    private static UserResponse ToResponse(User user) => new(
        user.Id, user.Email, user.Name, user.PictureUrl,
        HasPassword: user.PasswordHash is not null,
        HasGoogle: user.GoogleSubjectId is not null);
}
