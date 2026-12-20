using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;
using MockInterview.Api.Llm;
using MockInterview.Api.Resumes;

namespace MockInterview.Api.Jobs;

public record ScanStatusResponse(bool Running, DateTime? LastScanAt, int JobCount);

public record ImportJobRequest(string? Url);

public record MatchesResponse(JobMatch[] Items, int Total, DateTime? LastScanAt);

public record JobDetail : JobMatch
{
    public JobDetail(JobMatch match, string descriptionText) : base(match) => DescriptionText = descriptionText;

    public string DescriptionText { get; }
}

public static class JobEndpoints
{
    private const int PageSize = 20;
    private const int MaxPostedWithinHours = 14 * 24; // older jobs are only here because someone opened them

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
        services.AddScoped<JobImporter>();
        services.AddScoped<FitReporter>();
        services.AddSingleton<JobScanner>();
        services.AddSingleton<JobScanTrigger>();
        services.AddHostedService<JobScanService>();
    }

    public static void MapJobEndpoints(this WebApplication app)
    {
        var jobs = app.MapGroup("/api/jobs").RequireAuthorization();
        jobs.MapGet("/matches", GetMatches).RequireRateLimiting(JobRateLimits.Matches);
        jobs.MapGet("/{id:guid}", Get);
        jobs.MapPost("/{id:guid}/fit", GetFitReport).RequireRateLimiting(JobRateLimits.Fit);
        jobs.MapPost("/import", Import).RequireRateLimiting(JobRateLimits.Import);
        jobs.MapGet("/scan-status", GetScanStatus);
        if (app.Environment.IsDevelopment())
        {
            jobs.MapPost("/scan", StartScan);
        }
    }

    private static async Task<IResult> GetMatches(
        ClaimsPrincipal principal, AppDbContext db, ResumeProfiles profiles, CancellationToken cancellationToken,
        Guid? resumeId = null, string? title = null, int postedWithinHours = 72, bool needsSponsorship = false,
        string level = "any", int page = 1)
    {
        // Enum.TryParse alone would also accept numbers.
        if (!Enum.TryParse<JobLevel>(level, ignoreCase: true, out var jobLevel) || jobLevel.ToApiName() != level.ToLowerInvariant())
        {
            return ApiResults.Error("The level must be any, intern, junior or mid.", StatusCodes.Status400BadRequest);
        }

        if (title?.Length > 100)
        {
            return ApiResults.Error("The title is longer than 100 characters.", StatusCodes.Status400BadRequest);
        }

        var profile = await profiles.FindOwnAsync(principal.GetUserId(), resumeId);
        if (profile is null)
        {
            return ResumeNotFound();
        }

        var since = DateTime.UtcNow.AddHours(-Math.Clamp(postedWithinHours, 1, MaxPostedWithinHours));
        var jobs = await SelectFacts(db.Jobs
                .Where(job => job.IsUsBased && job.PostedAt >= since)
                .Where(job => !needsSponsorship || job.Sponsorship != Sponsorship.Blocked))
            .ToListAsync(cancellationToken);
        var matches = jobs
            .Where(job => JobMatcher.IsLevel(job.Title, job.MinYears, jobLevel))
            .Select(job => JobMatcher.Match(job, profile, title, needsSponsorship))
            .ToArray();
        return Results.Ok(new MatchesResponse(
            [.. matches
                .OrderByDescending(match => match.FitScore).ThenByDescending(match => match.PostedAt).ThenBy(match => match.Id)
                .Skip((int)Math.Min(int.MaxValue, (Math.Max(1, page) - 1L) * PageSize)).Take(PageSize)],
            matches.Length, await GetLastScanAsync(db, cancellationToken)));
    }

    /// <param name="title">Not needed, but gives the same score as a search for this title.</param>
    private static async Task<IResult> Get(
        Guid id, ClaimsPrincipal principal, AppDbContext db, ResumeProfiles profiles,
        CancellationToken cancellationToken, Guid? resumeId = null, string? title = null, bool needsSponsorship = false)
    {
        var profile = await profiles.FindOwnAsync(principal.GetUserId(), resumeId);
        if (profile is null && resumeId is not null)
        {
            return ResumeNotFound();
        }

        var detail = await FindDetailAsync(db, id, profile, title, needsSponsorship, cancellationToken);
        return detail is null ? JobNotFound() : Results.Ok(detail);
    }

    // Doesn't stop when the client disconnects: the AI call is already paid for, so the result is saved anyway.
    private static async Task<IResult> GetFitReport(
        Guid id, Guid resumeId, ClaimsPrincipal principal, AppDbContext db, FitReporter reporter)
    {
        var userId = principal.GetUserId();
        var resume = await db.Resumes.AsNoTracking()
            .SingleOrDefaultAsync(resume => resume.Id == resumeId && resume.UserId == userId);
        if (resume is null)
        {
            return ResumeNotFound();
        }

        var job = await db.Jobs.AsNoTracking().Include(job => job.Company).SingleOrDefaultAsync(job => job.Id == id);
        if (job is null)
        {
            return JobNotFound();
        }

        try
        {
            return Results.Ok(await reporter.GetAsync(resume, job));
        }
        catch (LlmUnavailableException e)
        {
            return ApiResults.Error(e.Message, StatusCodes.Status503ServiceUnavailable);
        }
        catch (InvalidLlmOutputException)
        {
            return ApiResults.Error(
                "The AI returned an unusable result twice. Please try again.", StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> Import(
        ImportJobRequest request, ClaimsPrincipal principal, AppDbContext db, ResumeProfiles profiles,
        JobImporter importer, ILogger<JobImporter> logger, CancellationToken cancellationToken, Guid? resumeId = null)
    {
        if (!JobLink.TryParse(request.Url, out var link))
        {
            return ApiResults.Error(
                "Only Greenhouse, Lever and Ashby links are supported", StatusCodes.Status400BadRequest);
        }

        // Compared with the latest resume if the request doesn't name one.
        var profile = await profiles.FindOwnAsync(principal.GetUserId(), resumeId);
        if (profile is null && resumeId is not null)
        {
            return ResumeNotFound();
        }

        Guid? id;
        try
        {
            id = await importer.ImportAsync(link, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Could not import from {Ats}/{Slug}: {Error}", link.Ats, link.Slug, e.Message);
            return ApiResults.Error(
                "The job board did not respond. Please try again.", StatusCodes.Status503ServiceUnavailable);
        }

        return id is null
            ? ApiResults.Error("This posting was not found. It may have been closed.", StatusCodes.Status400BadRequest)
            : Results.Ok(await FindDetailAsync(db, id.Value, profile, null, false, cancellationToken));
    }

    private static async Task<JobDetail?> FindDetailAsync(
        AppDbContext db, Guid id, ResumeProfile? profile, string? title, bool needsSponsorship,
        CancellationToken cancellationToken)
    {
        var jobs = db.Jobs.Where(job => job.Id == id);
        var description = await jobs.Select(job => job.DescriptionText).SingleOrDefaultAsync(cancellationToken);
        var facts = await SelectFacts(jobs).SingleOrDefaultAsync(cancellationToken);
        return description is null || facts is null
            ? null
            : new JobDetail(JobMatcher.Match(facts, profile, title, needsSponsorship), description);
    }

    private static IQueryable<JobFacts> SelectFacts(IQueryable<Job> jobs) =>
        jobs.Select(job => new JobFacts(
            job.Id, job.Company.Name, job.Company.Domain, job.Title, job.Location, job.IsRemote, job.PostedAt, job.Url,
            job.MinYears, job.Salary, job.Sponsorship, job.Skills));

    private static IResult ResumeNotFound() =>
        ApiResults.Error("Resume not found.", StatusCodes.Status404NotFound);

    private static IResult JobNotFound() =>
        ApiResults.Error("This job was not found. It may have been taken down.", StatusCodes.Status404NotFound);

    private static IResult StartScan(JobScanTrigger trigger) => trigger.TryStart()
        ? Results.Accepted("/api/jobs/scan-status")
        : ApiResults.Error("A scan is already running.", StatusCodes.Status409Conflict);

    private static async Task<ScanStatusResponse> GetScanStatus(
        AppDbContext db, JobScanTrigger trigger, CancellationToken cancellationToken) =>
        new(trigger.Running, await GetLastScanAsync(db, cancellationToken), await db.Jobs.CountAsync(cancellationToken));

    private static Task<DateTime?> GetLastScanAsync(AppDbContext db, CancellationToken cancellationToken) =>
        db.JobScans.MaxAsync(scan => (DateTime?)scan.FinishedAt, cancellationToken);
}
