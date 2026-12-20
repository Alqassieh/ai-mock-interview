using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

public record ScanStatusResponse(bool Running, DateTime? LastScanAt, int JobCount);

public static class JobEndpoints
{
    public static void AddJobs(this IServiceCollection services)
    {
        services.AddOptions<JobOptions>().BindConfiguration("Jobs")
            .Validate(options => options.ScanHour is >= 0 and <= 23, "Jobs:ScanHour must be between 0 and 23.")
            .ValidateOnStart();
        services.AddHttpClient<JobBoardClient>(JobBoardClient.Configure)
            .ConfigurePrimaryHttpMessageHandler(JobBoardClient.CreateHandler)
            .RemoveAllLoggers(); // a scan makes more than a thousand requests
        services.AddScoped<CompanySeeder>();
        services.AddScoped<JobStore>();
        services.AddSingleton<JobScanner>();
        services.AddSingleton<JobScanTrigger>();
        services.AddHostedService<JobScanService>();
    }

    public static void MapJobEndpoints(this WebApplication app)
    {
        var jobs = app.MapGroup("/api/jobs").RequireAuthorization();
        jobs.MapGet("/scan-status", GetScanStatus);
        if (app.Environment.IsDevelopment())
        {
            jobs.MapPost("/scan", StartScan);
        }
    }

    private static IResult StartScan(JobScanTrigger trigger) => trigger.TryStart()
        ? Results.Accepted("/api/jobs/scan-status")
        : ApiResults.Error("A scan is already running.", StatusCodes.Status409Conflict);

    private static async Task<ScanStatusResponse> GetScanStatus(
        AppDbContext db, JobScanTrigger trigger, CancellationToken cancellationToken) =>
        new(trigger.Running, await GetLastScanAsync(db, cancellationToken), await db.Jobs.CountAsync(cancellationToken));

    private static Task<DateTime?> GetLastScanAsync(AppDbContext db, CancellationToken cancellationToken) =>
        db.JobScans.MaxAsync(scan => (DateTime?)scan.FinishedAt, cancellationToken);
}
