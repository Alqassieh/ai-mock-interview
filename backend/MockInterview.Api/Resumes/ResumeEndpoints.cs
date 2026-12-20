using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;

namespace MockInterview.Api.Resumes;

public record ResumeSummary(Guid Id, string FileName, DateTime UploadedAt);

public record ResumeDetail(Guid Id, string FileName, DateTime UploadedAt, string ExtractedText);

public static class ResumeEndpoints
{
    private const int MaxFileSize = 5 * 1024 * 1024;
    private const int MinTextLength = 100;

    // Above MaxFileSize, so that slightly too large files still get our own error message.
    private const int MaxRequestSize = 10 * 1024 * 1024;

    public static void MapResumeEndpoints(this WebApplication app)
    {
        var resumes = app.MapGroup("/api/resumes").RequireAuthorization();
        resumes.MapPost("/", Upload)
            // By default, uploads over 64 KB are buffered in a temporary file. Keep them in memory.
            .WithFormOptions(memoryBufferThreshold: MaxRequestSize, multipartBodyLengthLimit: MaxRequestSize)
            // The SameSite=Strict session cookie already protects against cross-site requests.
            .DisableAntiforgery();
        resumes.MapGet("/", List);
        resumes.MapGet("/{id:guid}", Get);
        resumes.MapDelete("/{id:guid}", Delete);
    }

    private static async Task<IResult> Upload(
        IFormFile? file, ClaimsPrincipal principal, AppDbContext db, ResumeProfiles profiles, ILogger<Resume> logger)
    {
        if (file is null || file.Length == 0)
        {
            return Error("The file is empty. Choose a PDF or DOCX file.");
        }

        if (file.Length > MaxFileSize)
        {
            return Error("The file is larger than 5 MB.", StatusCodes.Status413PayloadTooLarge);
        }

        var content = new byte[file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content);
        }

        var extension = ResumeTextExtractor.DetectExtension(content);
        if (extension is null || !file.FileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return Error("Only PDF and DOCX files are accepted, and the content must match the file extension.");
        }

        string text;
        try
        {
            text = ResumeTextExtractor.Extract(content, extension);
        }
        // The parsers throw many different exception types on corrupt files.
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not read an uploaded {Extension} file", extension);
            return Error("The file could not be read. It may be damaged or password-protected.");
        }

        if (text.Length < MinTextLength)
        {
            return Error("Almost no text was found in the file. If it is a scan or an image, "
                + "upload a version with selectable text instead.");
        }

        var resume = new Resume
        {
            UserId = principal.GetUserId(),
            FileName = ResumeFileName.Sanitize(file.FileName, extension),
            ExtractedText = text,
            UploadedAt = DateTime.UtcNow,
        };
        db.Resumes.Add(resume);
        await db.SaveChangesAsync();
        await profiles.GetAsync(resume.Id, resume.ExtractedText);

        return Results.Created(
            $"/api/resumes/{resume.Id}", new ResumeSummary(resume.Id, resume.FileName, resume.UploadedAt));
    }

    private static Task<List<ResumeSummary>> List(ClaimsPrincipal principal, AppDbContext db) =>
        OwnResumes(db, principal)
            .OrderByDescending(resume => resume.UploadedAt)
            .Select(resume => new ResumeSummary(resume.Id, resume.FileName, resume.UploadedAt))
            .ToListAsync();

    private static async Task<IResult> Get(Guid id, ClaimsPrincipal principal, AppDbContext db)
    {
        var resume = await OwnResumes(db, principal)
            .Where(resume => resume.Id == id)
            .Select(resume => new ResumeDetail(
                resume.Id, resume.FileName, resume.UploadedAt, resume.ExtractedText))
            .SingleOrDefaultAsync();
        return resume is null ? Results.NotFound() : Results.Ok(resume);
    }

    private static async Task<IResult> Delete(Guid id, ClaimsPrincipal principal, AppDbContext db)
    {
        var deleted = await OwnResumes(db, principal).Where(resume => resume.Id == id).ExecuteDeleteAsync();
        return deleted == 0 ? Results.NotFound() : Results.NoContent();
    }

    // Every query goes through this filter, so another user's resume looks exactly like a missing one.
    private static IQueryable<Resume> OwnResumes(AppDbContext db, ClaimsPrincipal principal)
    {
        var userId = principal.GetUserId();
        return db.Resumes.Where(resume => resume.UserId == userId);
    }

    private static IResult Error(string message, int statusCode = StatusCodes.Status400BadRequest) =>
        ApiResults.Error(message, statusCode);
}
