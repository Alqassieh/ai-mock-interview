using System.Security.Claims;

namespace MockInterview.Api.Auth;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in user's ID. Only call this on endpoints that require authorization.</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
