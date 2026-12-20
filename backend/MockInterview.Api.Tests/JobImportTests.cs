using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

public class JobImportTests(ApiFactory factory) : JobTests(factory)
{
    private const string Id = "a6f959cb-1076-40d5-bfd1-7293cc77826b";

    [Theory]
    [InlineData("https://boards.greenhouse.io/stripe/jobs/8138044", Ats.Greenhouse, "stripe", "8138044")]
    [InlineData("https://job-boards.greenhouse.io/stripe/jobs/8138044?gh_src=x#app", Ats.Greenhouse, "stripe", "8138044")]
    [InlineData("https://boards.greenhouse.io/embed/job_app?for=stripe&token=8138044", Ats.Greenhouse, "stripe", "8138044")]
    [InlineData($"https://jobs.lever.co/cloudinary/{Id}", Ats.Lever, "cloudinary", Id)]
    [InlineData($"https://jobs.lever.co/cloudinary/{Id}/apply?x=1", Ats.Lever, "cloudinary", Id)]
    [InlineData($"https://jobs.ashbyhq.com/ramp/{Id}/application", Ats.Ashby, "ramp", Id)]
    [InlineData("https://jobs.ashbyhq.com/Acme%20Labs/A6F959CB-1076-40D5-BFD1-7293CC77826B", Ats.Ashby, "Acme Labs", Id)]
    [InlineData($" JOBS.LEVER.CO/acme/{Id} ", Ats.Lever, "acme", Id)]
    public void Parses_links(string url, Ats ats, string slug, string id)
    {
        Assert.True(JobLink.TryParse(url, out var link));
        Assert.Equal(new JobLink(ats, slug, id), link);
    }

    public static TheoryData<string?> UnsupportedLinks => new()
    {
        null, "", "   ", "not a link", "https://www.linkedin.com/jobs/view/123",
        "https://boards.greenhouse.io/stripe", "https://jobs.lever.co/cloudinary", "https://jobs.ashbyhq.com/ramp/123",
        "https://boards.greenhouse.io/stripe/jobs/abc",
        // Attempts to reach other addresses
        "http://localhost:5432/acme/jobs/1", "http://127.0.0.1/acme/jobs/1", "http://[::1]/acme/jobs/1",
        "http://169.254.169.254/latest/meta-data/", "file:///etc/passwd", "gopher://boards.greenhouse.io/a/jobs/1",
        "https://boards.greenhouse.io.evil.example/acme/jobs/1", "https://evil.example/boards.greenhouse.io/acme/jobs/1",
        "https://evilboards.greenhouse.io/acme/jobs/1",
        $"https://jobs.lever.co@evil.example/acme/{Id}", $"https://evil.example@jobs.lever.co/acme/{Id}",
        $"https://jobs.lever.co:8080/acme/{Id}", $"https://evil.example#jobs.lever.co/acme/{Id}",
        $"https://evil.example\\@jobs.lever.co/acme/{Id}",
        // Attempts to change the path on the job board's API
        "https://boards.greenhouse.io/..%2F..%2Fadmin/jobs/1", "https://boards.greenhouse.io/acme%3Fx=/jobs/1",
        "https://boards.greenhouse.io/acme%0d%0aHost:evil/jobs/1", "https://boards.greenhouse.io/acme%00/jobs/1",
        "https://boards.greenhouse.io/acme/jobs/1%2F..%2F2", "https://boards.greenhouse.io/embed/job_app?for=../x&token=1",
        $"https://jobs.ashbyhq.com/acme/{Id}%2F..",
        "https://boards.greenhouse.io/" + new string('a', 3000) + "/jobs/1",
    };

    [Theory]
    [MemberData(nameof(UnsupportedLinks))]
    public void Rejects_other_links(string? url) => Assert.False(JobLink.TryParse(url, out _));

    [Fact]
    public async Task Rejected_links_are_never_requested()
    {
        var client = await SignIn("a");

        var response = await Import(client, "http://169.254.169.254/latest/meta-data/");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Only Greenhouse, Lever and Ashby links are supported", await response.Content.ReadAsStringAsync());
        Assert.Empty(Boards.Requests);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Import(CreateClient(), "x")).StatusCode);
    }

    [Fact]
    public async Task Imports_an_old_foreign_posting_of_an_unknown_company()
    {
        var slug = $"{Prefix}-new";
        var posting = new
        {
            id = Id + Prefix, // unused: the API's own ID counts
            text = "Platform Engineer",
            country = "DE",
            categories = new { location = "Berlin" },
            createdAt = DateTimeOffset.UtcNow.AddDays(-90).ToUnixTimeMilliseconds(),
            hostedUrl = $"https://jobs.lever.co/{slug}/{Id}",
            description = "<p>C# and Docker.</p>",
        };
        Boards.Pages[$"https://api.lever.co/v0/postings/{slug}/{Id}?mode=json"] = JsonSerializer.Serialize(posting);
        var client = await SignIn("a");
        await UploadResume(client);

        // In parallel, like a double click.
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 3).Select(_ => Import(client, $"https://jobs.lever.co/{slug}/{Id}/apply")));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var job = await responses[0].Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Platform Engineer", job.GetProperty("title").GetString());
        Assert.Equal("C# and Docker.", job.GetProperty("descriptionText").GetString());
        Assert.Equal("C#", job.GetProperty("matchedSkills")[0].GetString()); // compared with the latest resume
        Assert.EndsWith(" New", job.GetProperty("company").GetString());
        Assert.Equal(JsonValueKind.Null, job.GetProperty("companyDomain").ValueKind);
        Assert.All(Boards.Requests, url => Assert.StartsWith("https://api.lever.co/", url));

        var company = await WithDb(db => db.Companies.SingleAsync(company => company.Slug == slug));
        Assert.False(Assert.Single(await GetJobs(company)).IsUsBased);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/jobs/{job.GetProperty("id").GetGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Reports_missing_postings_and_unreadable_answers()
    {
        var client = await SignIn("a");
        var url = $"https://jobs.lever.co/{Prefix}/{Id}";

        var missing = await Import(client, url);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("may have been closed", await missing.Content.ReadAsStringAsync());

        Boards.Pages[$"https://api.lever.co/v0/postings/{Prefix}/{Id}?mode=json"] = "<html>";
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Import(client, url)).StatusCode);
    }

    [Fact]
    public async Task Limits_requests_per_user()
    {
        var client = await SignIn("a");
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await Import(client, "x")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Import(client, "x")).StatusCode);
    }

    private static Task<HttpResponseMessage> Import(HttpClient client, string url) =>
        client.PostAsJsonAsync("/api/jobs/import", new ImportJobRequest(url));
}
