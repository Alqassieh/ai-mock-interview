using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>Saves postings as jobs.</summary>
public class JobStore(AppDbContext db)
{
    /// <summary>Adds new postings and updates known ones, which are found by job board and external ID.</summary>
    public async Task<List<Job>> UpsertAsync(
        Company company, IReadOnlyCollection<JobPosting> postings, DateTime now, CancellationToken cancellationToken)
    {
        var ids = postings.Select(posting => posting.ExternalId).ToArray();
        var known = await db.Jobs.Where(job => job.Ats == company.Ats && ids.Contains(job.ExternalId))
            .ToDictionaryAsync(job => job.ExternalId, cancellationToken);

        var jobs = new List<Job>();
        foreach (var posting in postings)
        {
            var description = HtmlText.Strip(posting.DescriptionHtml);
            if (!known.TryGetValue(posting.ExternalId, out var job))
            {
                job = new Job
                {
                    CompanyId = company.Id,
                    Ats = company.Ats,
                    ExternalId = posting.ExternalId,
                    Title = posting.Title,
                    Location = posting.Location,
                    Url = posting.Url,
                    DescriptionText = description,
                    Fingerprint = "",
                    FirstSeenAt = now,
                };
                db.Jobs.Add(job);
            }

            job.Title = posting.Title;
            job.Location = posting.Location;
            job.IsRemote = posting.IsRemote;
            job.IsUsBased = posting.IsUsBased;
            job.Url = posting.Url;
            job.PostedAt = posting.PostedAt;
            job.DescriptionText = description;
            job.Fingerprint = Fingerprint(posting.Title, description, posting.Location);
            job.Salary = posting.Salary ?? SalaryRule.Find(description);
            job.MinYears = ExperienceRule.FindMinYears(description);
            job.Sponsorship = SponsorshipRule.Detect(description);
            job.Skills = SkillCatalog.Find($"{posting.Title}\n{description}");
            job.LastSeenAt = now;
            jobs.Add(job);
        }

        await db.SaveChangesAsync(cancellationToken);
        return jobs;
    }

    public static string Fingerprint(string title, string description, string location) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{title}\n{description}\n{location}")));
}
