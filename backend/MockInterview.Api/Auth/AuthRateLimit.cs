using System.Globalization;
using System.Threading.RateLimiting;

namespace MockInterview.Api.Auth;

/// <summary>Limits each IP address to 5 requests per minute, counted separately for every endpoint.</summary>
public static class AuthRateLimit
{
    public const string Policy = "auth";

    public static IServiceCollection AddAuthRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
                (context.Connection.RemoteIpAddress, context.GetEndpoint()),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));

            options.OnRejected = async (rejected, _) =>
            {
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    rejected.HttpContext.Response.Headers.RetryAfter =
                        Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                await ApiResults.Error("Too many attempts. Please wait a minute and try again.",
                    StatusCodes.Status429TooManyRequests).ExecuteAsync(rejected.HttpContext);
            };
        });
}
