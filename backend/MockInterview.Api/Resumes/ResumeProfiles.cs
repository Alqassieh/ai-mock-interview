using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Resumes;

public class ResumeProfiles(AppDbContext db)
{
    /// <summary>Loads the profile, or computes and saves it for a new resume or one from before profiles existed.</summary>
    public async Task<ResumeProfile> GetAsync(Guid resumeId, string resumeText)
    {
        if (await FindAsync(resumeId) is { } existing)
        {
            return existing;
        }

        var skills = SkillCatalog.Find(resumeText);
        var years = ResumeExperience.EstimateYears(resumeText, DateTime.UtcNow);

        // Does nothing if a parallel request was faster, or if the resume was just deleted.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "ResumeProfiles" ("ResumeId", "Skills", "EstimatedYears")
            SELECT "Id", {skills}, {years} FROM "Resumes" WHERE "Id" = {resumeId}
            ON CONFLICT DO NOTHING
            """);
        return new ResumeProfile { ResumeId = resumeId, Skills = skills, EstimatedYears = years };
    }

    /// <summary>
    /// Loads the profile of one of the user's resumes, or of the latest one if no ID is given.
    /// Null if there is no such resume.
    /// </summary>
    public async Task<ResumeProfile?> FindOwnAsync(Guid userId, Guid? resumeId)
    {
        var resume = await db.Resumes.AsNoTracking()
            .Where(resume => resume.UserId == userId && (resumeId == null || resume.Id == resumeId))
            .OrderByDescending(resume => resume.UploadedAt)
            .FirstOrDefaultAsync();
        return resume is null ? null : await GetAsync(resume.Id, resume.ExtractedText);
    }

    private Task<ResumeProfile?> FindAsync(Guid resumeId) =>
        db.ResumeProfiles.AsNoTracking().SingleOrDefaultAsync(profile => profile.ResumeId == resumeId);
}
