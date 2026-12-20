using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

public class JobScanTests(ApiFactory factory) : JobTests(factory)
{
    [Fact]
    public async Task Keeps_fresh_us_jobs_and_updates_them()
    {
        var company = await AddCompany();
        SetBoard(company,
            Posting("new", "Engineer"), Posting("old", "Engineer", daysAgo: 8), Posting("foreign", "Engineer", "Berlin, DE"));
        Assert.True(await Scan(company));
        var first = Assert.Single(await GetJobs(company));
        Assert.Equal(("new", "Engineer", "Austin, TX"), (first.ExternalId[(first.ExternalId.IndexOf('/') + 1)..], first.Title, first.Location));
        Assert.Equal(JobStore.Fingerprint("Engineer", first.DescriptionText, "Austin, TX"), first.Fingerprint);

        SetBoard(company, Posting("new", "Senior Engineer"));
        Assert.True(await Scan(company));

        var second = Assert.Single(await GetJobs(company));
        Assert.Equal((first.Id, "Senior Engineer", first.FirstSeenAt), (second.Id, second.Title, second.FirstSeenAt));
        Assert.NotEqual(first.Fingerprint, second.Fingerprint);
        Assert.True(second.LastSeenAt > first.LastSeenAt);
    }

    [Fact]
    public async Task Deletes_jobs_that_were_not_seen_for_14_days()
    {
        var company = await AddCompany();
        SetBoard(company, Posting("open", "Engineer"), Posting("closed", "Engineer"));
        await Scan(company);
        await WithDb(db => db.Jobs.Where(job => job.CompanyId == company.Id).ExecuteUpdateAsync(set => set
            .SetProperty(job => job.LastSeenAt, DateTime.UtcNow.AddDays(-15))
            .SetProperty(job => job.PostedAt, DateTime.UtcNow.AddDays(-15))));

        // Still on the board, although too old to be added now.
        SetBoard(company, Posting("open", "Engineer", daysAgo: 15));
        await Scan(company);
        await WithDb(db => JobScanner.DeleteUnseenAsync(db, DateTime.UtcNow, default));

        Assert.EndsWith("open", Assert.Single(await GetJobs(company)).ExternalId);
    }

    [Fact]
    public async Task A_failing_company_does_not_throw()
    {
        var missing = await AddCompany();
        var broken = await AddCompany();
        Boards.Pages[BoardUrl(broken)] = "<html>not JSON</html>";

        Assert.False(await Scan(missing));
        Assert.False(await Scan(broken));
    }

    [Theory]
    [InlineData(3, true, 4)]
    [InlineData(4, false, 4)] // gives up
    public async Task Tries_again_after_too_many_requests(int rejected, bool succeeds, int requests)
    {
        Services.GetRequiredService<JobScanner>().RetryDelay = TimeSpan.Zero;
        var company = await AddCompany();
        SetBoard(company, Posting("new", "Engineer"));
        Boards.TooManyRequests = rejected;

        Assert.Equal(succeeds, await Scan(company));

        Assert.Equal(requests, Boards.Requests.Count);
    }

    [Fact]
    public async Task Starts_one_scan_at_a_time()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await CreateClient().PostAsync("/api/jobs/scan", null)).StatusCode);
        var client = await SignIn("a");
        Assert.False((await Status()).GetProperty("running").GetBoolean());

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync("/api/jobs/scan", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/jobs/scan", null)).StatusCode);
        var status = await Status();
        Assert.True(status.GetProperty("running").GetBoolean());
        Assert.True(status.TryGetProperty("lastScanAt", out _));
        Assert.True(status.GetProperty("jobCount").GetInt32() >= 0);

        Task<JsonElement> Status() => client.GetFromJsonAsync<JsonElement>("/api/jobs/scan-status");
    }

    [Theory]
    [InlineData("2026-12-20T07:59:00Z", "2026-12-20T08:00:00Z")]
    [InlineData("2026-12-20T08:00:00Z", "2026-12-21T08:00:00Z")]
    public void Scans_once_a_day(string now, string next) =>
        Assert.Equal(DateTimeOffset.Parse(next).UtcDateTime, JobScanService.NextScan(DateTimeOffset.Parse(now).UtcDateTime, 8));
}
