using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>Saves the posting behind a link, whatever its age and location.</summary>
public class JobImporter(AppDbContext db, JobBoardClient boards, JobStore store)
{
    /// <returns>The job's ID, or null if the job board doesn't have this posting.</returns>
    public async Task<Guid?> ImportAsync(JobLink link, CancellationToken cancellationToken)
    {
        // Lever's slugs are case-sensitive, so the spelling that is known to work is better than the link's.
        var slug = await FindCompanies(link).Select(company => company.Slug).FirstOrDefaultAsync(cancellationToken)
            ?? link.Slug;
        var posting = await boards.GetPostingAsync(link.Ats, slug, link.ExternalId, cancellationToken);
        if (posting is null)
        {
            return null;
        }

        if (!await FindCompanies(link).AnyAsync(cancellationToken))
        {
            var name = await boards.GetCompanyNameAsync(link.Ats, slug, cancellationToken)
                ?? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(slug.Replace('-', ' ').Replace('_', ' '));
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "Companies" ("Id", "Name", "Ats", "Slug")
                VALUES ({Guid.CreateVersion7()}, {name}, {link.Ats.ToApiName()}, {slug})
                ON CONFLICT DO NOTHING
                """, cancellationToken);
        }

        var company = await FindCompanies(link).FirstAsync(cancellationToken);
        try
        {
            return await SaveAsync(company, posting, cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A parallel request or scan added the same job. Now it can be updated instead.
            db.ChangeTracker.Clear();
            return await SaveAsync(company, posting, cancellationToken);
        }
    }

    private async Task<Guid> SaveAsync(Company company, JobPosting posting, CancellationToken cancellationToken) =>
        (await store.UpsertAsync(company, [posting], DateTime.UtcNow, cancellationToken)).Single().Id;

    private IQueryable<Company> FindCompanies(JobLink link) =>
        db.Companies.AsNoTracking()
            .Where(company => company.Ats == link.Ats && company.Slug.ToLower() == link.Slug.ToLower())
            .OrderBy(company => company.Id);
}
