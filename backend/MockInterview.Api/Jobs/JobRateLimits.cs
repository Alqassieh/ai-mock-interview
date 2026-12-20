using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using MockInterview.Api.Auth;

namespace MockInterview.Api.Jobs;

/// <summary>Limits per user and minute. What happens to rejected requests is set up with the sign-in limits.</summary>
public static class JobRateLimits
{
    public const string Matches = "job-matches";
    public const string Fit = "job-fit";
    public const string Import = "job-import";

    public static void AddJobRateLimits(this IServiceCollection services) =>
        services.Configure<RateLimiterOptions>(options =>
        {
            Add(options, Matches, 60);
            Add(options, Fit, 10);
            Add(options, Import, 10);
        });

    private static void Add(RateLimiterOptions options, string policy, int perMinute) =>
        options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
            context.User.GetUserId(),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));
}
