using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

namespace MockInterview.Api.Auth;

public record GoogleLoginRequest(string? IdToken);

public record UserResponse(Guid Id, string Email, string Name, string? PictureUrl);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/google", LoginWithGoogle);
        auth.MapGet("/me", GetCurrentUser).RequireAuthorization();
        auth.MapPost("/logout", Logout);
    }

    private static async Task<IResult> LoginWithGoogle(
        GoogleLoginRequest request, IGoogleTokenVerifier verifier, AppDbContext db, HttpContext context)
    {
        var payload = string.IsNullOrEmpty(request.IdToken) ? null : await verifier.VerifyAsync(request.IdToken);
        if (payload is null)
        {
            return Results.Unauthorized();
        }

        var now = DateTime.UtcNow;
        var user = await db.Users.SingleOrDefaultAsync(u => u.GoogleSubjectId == payload.Subject);
        if (user is null)
        {
            user = new User
            {
                GoogleSubjectId = payload.Subject,
                Email = payload.Email,
                Name = payload.Name ?? payload.Email,
                PictureUrl = payload.Picture,
                CreatedAt = now,
            };
            db.Users.Add(user);
        }

        user.LastLoginAt = now;
        await db.SaveChangesAsync();

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await context.SignInAsync(
            new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });

        return Results.Ok(ToResponse(user));
    }

    private static async Task<IResult> GetCurrentUser(ClaimsPrincipal principal, AppDbContext db)
    {
        var id = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.Users.FindAsync(id);

        // The session can outlive the user, e.g. after the database is reset.
        return user is null ? Results.Unauthorized() : Results.Ok(ToResponse(user));
    }

    // Sets the status directly: a handler taking only HttpContext is a RequestDelegate, whose result is ignored.
    private static async Task Logout(HttpContext context)
    {
        await context.SignOutAsync();
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    private static UserResponse ToResponse(User user) => new(user.Id, user.Email, user.Name, user.PictureUrl);
}
