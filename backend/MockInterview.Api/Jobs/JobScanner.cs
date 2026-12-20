using System.Diagnostics;
using System.Net;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>Reads the job boards of all companies and keeps the fresh US jobs.</summary>
public class JobScanner(IServiceScopeFactory scopes, ILogger<JobScanner> logger)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan KeepUnseen = TimeSpan.FromDays(14);

    private const int MaxConcurrency = 8;
    private const int MaxAttempts = 4;

    /// <summary>How long to wait when a job board says there were too many requests; longer every time.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(15);

    public async Task ScanAllAsync(CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        var timer = Stopwatch.StartNew();
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CompanySeeder>().SeedAsync(cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var companies = await db.Companies.AsNoTracking().ToArrayAsync(cancellationToken);

        var failed = 0;
        await Parallel.ForEachAsync(
            // In random order, to spread the requests over the three job boards.
            companies.OrderBy(_ => Random.Shared.Next()),
            new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrency, CancellationToken = cancellationToken },
            async (company, token) =>
            {
                if (!await TryScanAsync(company, token))
                {
                    Interlocked.Increment(ref failed);
                }
            });

        if (failed == companies.Length)
        {
            // Most likely the network is down. Don't report the jobs as fresh.
            logger.LogError("The job scan failed for all {Count} companies", companies.Length);
            return;
        }

        var deleted = await DeleteUnseenAsync(db, DateTime.UtcNow, cancellationToken);
        db.JobScans.Add(new JobScan
        {
            StartedAt = started,
            FinishedAt = DateTime.UtcNow,
            CompaniesScanned = companies.Length - failed,
            CompaniesFailed = failed,
        });
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Job scan finished in {Seconds:F0} s: {Scanned} companies, {Failed} failed, {Deleted} old jobs deleted",
            timer.Elapsed.TotalSeconds, companies.Length - failed, failed, deleted);
    }

    /// <summary>Scans one company. Whatever goes wrong is logged and must not stop the scan.</summary>
    public async Task<bool> TryScanAsync(Company company, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var postings = await GetBoardAsync(
                scope.ServiceProvider.GetRequiredService<JobBoardClient>(), company, cancellationToken);
            var now = DateTime.UtcNow;

            // Saved jobs stay as long as they are on the board, even when they are too old to be added now.
            var ids = postings.Select(posting => posting.ExternalId).ToArray();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Jobs
                .Where(job => job.Ats == company.Ats && ids.Contains(job.ExternalId))
                .ExecuteUpdateAsync(set => set.SetProperty(job => job.LastSeenAt, now), cancellationToken);

            var fresh = postings.Where(posting => posting.IsUsBased && posting.PostedAt > now - MaxAge).ToArray();
            await scope.ServiceProvider.GetRequiredService<JobStore>()
                .UpsertAsync(company, fresh, now, cancellationToken);
            return true;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Could not scan {Ats}/{Slug}: {Error}", company.Ats, company.Slug, e.Message);
            return false;
        }
    }

    private async Task<JobPosting[]> GetBoardAsync(
        JobBoardClient client, Company company, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await client.GetBoardAsync(company.Ats, company.Slug, cancellationToken);
            }
            catch (HttpRequestException e)
                when (e.StatusCode == HttpStatusCode.TooManyRequests && attempt < MaxAttempts)
            {
                // Waiting here also slows down the whole scan, because only a few companies are scanned at a time.
                await Task.Delay(RetryDelay * attempt, cancellationToken);
            }
        }
    }

    public static Task<int> DeleteUnseenAsync(AppDbContext db, DateTime now, CancellationToken cancellationToken) =>
        db.Jobs.Where(job => job.LastSeenAt < now - KeepUnseen)
            // Interviews show the job they were made for.
            .Where(job => !db.Interviews.Any(interview => interview.JobId == job.Id))
            .ExecuteDeleteAsync(cancellationToken);
}
