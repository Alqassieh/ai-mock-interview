using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

public class JobMatchEndpointTests(ApiFactory factory) : JobTests(factory)
{
    // The database also has real jobs. A made-up word in the title puts the test's own jobs on top.
    private const string Title = "Zorbulator Wrangler";

    [Fact]
    public async Task Returns_the_best_matches_first()
    {
        var company = await AddCompany("Zorb Inc");
        SetBoard(company,
            Posting("1", Title, description: "C#, TypeScript and Docker."),
            Posting("2", Title, description: "C#, TypeScript and PostgreSQL. $100,000 - $120,000. Visa sponsorship is available."),
            Posting("3", Title, description: "C#, TypeScript and PostgreSQL. You must be a U.S. citizen."),
            Posting("4", Title, daysAgo: 4, description: "C#, TypeScript and PostgreSQL."));
        await Scan(company);
        var client = await SignIn("a");
        var resumeId = await UploadResume(client);

        var all = await Matches(client, $"resumeId={resumeId}&title={Title}");
        var mine = all.Items.Where(job => job.Company == "Zorb Inc").ToArray();
        Assert.Equal(3, mine.Length); // the fourth is older than 72 hours
        Assert.EndsWith("/1", mine[2].Url);
        Assert.Equal(mine, all.Items.Take(3));
        Assert.True(all.Items.Length <= 20 && all.Total >= all.Items.Length);

        var best = mine.Single(job => job.Url.EndsWith("/2"));
        Assert.Equal(("acme.example", "ok", "$100,000 - $120,000"), (best.CompanyDomain, best.Sponsorship, best.Salary));
        Assert.Equal(["C#", "TypeScript", "PostgreSQL"], best.MatchedSkills);

        var sponsored = await Matches(client, $"resumeId={resumeId}&title={Title}&needsSponsorship=true&postedWithinHours=168");
        Assert.Equal(["/2", "/4", "/1"],
            sponsored.Items.Where(job => job.Company == "Zorb Inc").Select(job => job.Url[^2..]));

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{best.Id}?resumeId={resumeId}");
        Assert.StartsWith("C#, TypeScript and PostgreSQL.", detail.GetProperty("descriptionText").GetString());
        Assert.Equal("Zorb Inc", detail.GetProperty("company").GetString());
        Assert.InRange(detail.GetProperty("fitScore").GetInt32(), 1, 100);
    }

    [Fact]
    public async Task Computes_missing_profiles_for_old_resumes()
    {
        var client = await SignIn("a");
        var resumeId = await UploadResume(client);
        Assert.Equal(["C#", "TypeScript", "PostgreSQL"], (await GetProfile())!.Skills);
        await WithDb(db => db.ResumeProfiles.Where(profile => profile.ResumeId == resumeId).ExecuteDeleteAsync());

        await Matches(client, $"resumeId={resumeId}");

        Assert.NotNull(await GetProfile());

        Task<ResumeProfile?> GetProfile() =>
            WithDb(db => db.ResumeProfiles.SingleOrDefaultAsync(profile => profile.ResumeId == resumeId));
    }

    [Fact]
    public async Task Rejects_bad_requests_and_other_users_resumes()
    {
        var client = await SignIn("a");
        var othersResume = await UploadResume(await SignIn("b"));
        Assert.Equal(HttpStatusCode.NotFound, await Status($"matches?resumeId={othersResume}"));

        var resumeId = await UploadResume(client);
        Assert.Equal(HttpStatusCode.OK, await Status($"matches?resumeId={resumeId}&level=mid&page=2147483647"));
        Assert.Equal(HttpStatusCode.BadRequest, await Status($"matches?resumeId={resumeId}&level=boss"));
        Assert.Equal(HttpStatusCode.BadRequest, await Status($"matches?resumeId={resumeId}&level=1"));
        Assert.Equal(HttpStatusCode.NotFound, await Status($"{Guid.NewGuid()}?resumeId={resumeId}"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await CreateClient().GetAsync("/api/jobs/matches")).StatusCode);

        async Task<HttpStatusCode> Status(string path) => (await client.GetAsync($"/api/jobs/{path}")).StatusCode;
    }

    [Fact]
    public async Task Limits_requests_per_user()
    {
        var client = await SignIn("a");
        var other = await SignIn("b");
        for (var i = 0; i < 60; i++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/jobs/matches")).StatusCode); // no resume
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/jobs/matches")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/jobs/matches")).StatusCode);
    }

    private static async Task<MatchesResponse> Matches(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<MatchesResponse>($"/api/jobs/matches?{query}"))!;
}
