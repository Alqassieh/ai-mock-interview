using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

/// <summary>Adds companies with fake job boards, and deletes them with their jobs afterwards.</summary>
public abstract class JobTests(ApiFactory factory) : SignedInTests(factory)
{
    // The database also has real companies, so everything a test adds gets a name of its own.
    protected string Prefix { get; } = $"test-{Guid.NewGuid():N}";

    public override async Task DisposeAsync()
    {
        await WithDb(db => db.Companies.Where(company => company.Slug.StartsWith(Prefix)).ExecuteDeleteAsync());
        await base.DisposeAsync();
    }

    protected async Task<Company> AddCompany(string name = "Acme")
    {
        var company = new Company
        {
            Name = name, Ats = Ats.Lever, Slug = $"{Prefix}-{Guid.NewGuid():N}", Domain = "acme.example",
        };
        await WithDb(db =>
        {
            db.Companies.Add(company);
            return db.SaveChangesAsync();
        });
        return company;
    }

    protected static string BoardUrl(Company company) => $"https://api.lever.co/v0/postings/{company.Slug}?mode=json";

    protected void SetBoard(Company company, params Func<Company, object>[] postings) =>
        Boards.Pages[BoardUrl(company)] = JsonSerializer.Serialize(postings.Select(posting => posting(company)));

    protected static Func<Company, object> Posting(
        string id, string title, string location = "Austin, TX", double daysAgo = 1,
        string description = "We build things.") => company => new
        {
            id = $"{company.Slug}/{id}",
            text = title,
            categories = new { location },
            createdAt = DateTimeOffset.UtcNow.AddDays(-daysAgo).ToUnixTimeMilliseconds(),
            hostedUrl = $"https://jobs.lever.co/{company.Slug}/{id}",
            description = $"<p>{description}</p>",
        };

    protected Task<bool> Scan(Company company) =>
        Services.GetRequiredService<JobScanner>().TryScanAsync(company, default);

    /// <summary>Puts a single job on the company's board, or updates it, and returns its ID.</summary>
    protected async Task<Guid> AddJob(Company company, string description, string title = "Backend Engineer")
    {
        SetBoard(company, Posting("job", title, description: description));
        Assert.True(await Scan(company));
        return Assert.Single(await GetJobs(company)).Id;
    }

    protected Task<List<Job>> GetJobs(Company company) =>
        WithDb(db => db.Jobs.AsNoTracking().Where(job => job.CompanyId == company.Id)
            .OrderBy(job => job.ExternalId).ToListAsync());
}
