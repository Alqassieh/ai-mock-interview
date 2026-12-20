using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using MockInterview.Api.Llm;
using MockInterview.Api.Resumes;

namespace MockInterview.Api.Jobs;

public record FitExperience(string Asked, string Yours, string Verdict);

public record FitReport(
    string Summary, string[] Strengths, string[] Gaps, FitExperience Experience, string[] ResumeTips);

/// <summary>Lets the AI explain how a resume fits a job. Saved, so that opening a job again costs nothing.</summary>
public class FitReporter(AppDbContext db, StructuredLlm llm, ResumeProfiles profiles)
{
    private const int MaxItems = 6;
    private const int MaxTextLength = 1500;

    // Makes parallel requests for the same report wait for the first one instead of paying for it again.
    // Different reports rarely share a lock.
    private static readonly SemaphoreSlim[] Locks = [.. Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1))];

    /// <exception cref="LlmUnavailableException">Trying again later may help.</exception>
    /// <exception cref="InvalidLlmOutputException">The AI's answer was unusable twice.</exception>
    public async Task<FitReport> GetAsync(Resume resume, Job job)
    {
        if (await FindAsync(resume.Id, job.Fingerprint) is { } saved)
        {
            return saved;
        }

        var key = Locks[(uint)HashCode.Combine(resume.Id, job.Fingerprint) % Locks.Length];
        await key.WaitAsync();
        try
        {
            return await FindAsync(resume.Id, job.Fingerprint) ?? await GenerateAsync(resume, job);
        }
        finally
        {
            key.Release();
        }
    }

    private async Task<FitReport?> FindAsync(Guid resumeId, string fingerprint)
    {
        var json = await db.JobFitReports
            .Where(report => report.ResumeId == resumeId && report.JobFingerprint == fingerprint)
            .Select(report => report.ReportJson)
            .SingleOrDefaultAsync();
        return json is null ? null : JsonSerializer.Deserialize<FitReport>(json, StructuredLlm.JsonOptions);
    }

    private async Task<FitReport> GenerateAsync(Resume resume, Job job)
    {
        var profile = await profiles.GetAsync(resume.Id, resume.ExtractedText);
        var report = await llm.GenerateAsync<FitReport>(
            "job-fit",
            new Dictionary<string, string>
            {
                ["jobTitle"] = job.Title,
                ["company"] = job.Company.Name,
                ["jobDescription"] = JobText.Shorten(job.DescriptionText),
                ["resumeText"] = resume.ExtractedText,
                ["matchedSkills"] = JobText.List(job.Skills.Intersect(profile.Skills)),
                ["missingSkills"] = JobText.List(job.Skills.Except(profile.Skills)),
                ["askedYears"] = job.MinYears is { } years ? $"at least {years}" : "not found",
                ["resumeYears"] = $"about {profile.EstimatedYears}",
            },
            Validate);

        // Does nothing if the resume was deleted in the meantime.
        var json = JsonSerializer.Serialize(report, StructuredLlm.JsonOptions);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "JobFitReports" ("ResumeId", "JobFingerprint", "ReportJson", "CreatedAt")
            SELECT "Id", {job.Fingerprint}, {json}::jsonb, {DateTime.UtcNow} FROM "Resumes" WHERE "Id" = {resume.Id}
            ON CONFLICT DO NOTHING
            """);
        return report;
    }

    private static void Validate(FitReport report)
    {
        string[][] lists = [report.Strengths, report.Gaps, report.ResumeTips];
        StructuredLlm.Require(lists.All(list => list.Length <= MaxItems), "A list has too many items.");
        string[] texts =
        [
            report.Summary, report.Experience.Asked, report.Experience.Yours, report.Experience.Verdict,
            .. lists.SelectMany(list => list),
        ];
        StructuredLlm.Require(texts.All(text => StructuredLlm.IsUsable(text) && text.Length <= MaxTextLength),
            "The report has empty or too long fields.");
    }
}
