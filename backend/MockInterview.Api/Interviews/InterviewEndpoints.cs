using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;
using MockInterview.Api.Llm;
using MockInterview.Api.Resumes;

namespace MockInterview.Api.Interviews;

/// <param name="JobId">Takes the title and description from this posting instead of the other two.</param>
/// <param name="JobDescription">Pasted by the user, optional.</param>
public record CreateInterviewRequest(
    Guid ResumeId, string? JobTitle = null, Guid? JobId = null, string? JobDescription = null);

public record InterviewJob(Guid Id, string Company, string Title, string Url);

public record InterviewListItem(
    Guid Id, string JobTitle, string Status, DateTime CreatedAt, int? OverallScore, InterviewJob? Job);

// Deliberately has no questions: they are only handed out one at a time during the interview.
// QuestionCount is the maximum: how many follow-ups are asked depends on the answers.
public record InterviewResponse(
    Guid Id, string JobTitle, string Status, DateTime CreatedAt, CvAnalysis Analysis,
    int QuestionCount, int SecondsPerQuestion, InterviewJob? Job);

public record QuestionResult(
    int Order, string Type, string Text, string Answer, bool TimedOut, int Score, string Feedback,
    string[] Strengths, string[] Missing, string KeyAnswer, int TopicIndex, bool IsFollowUp);

public record InterviewResults(
    Guid Id, string JobTitle, DateTime CreatedAt, InterviewSummary Summary, QuestionResult[] Questions,
    InterviewJob? Job);

public static class InterviewEndpoints
{
    public const int DailyLimit = 5;

    private const int MaxJobTitleLength = 100;

    public static void MapInterviewEndpoints(this WebApplication app)
    {
        var interviews = app.MapGroup("/api/interviews").RequireAuthorization();
        interviews.MapPost("/", Create);
        interviews.MapGet("/", List);
        interviews.MapGet("/{id:guid}", Get);
        interviews.MapGet("/{id:guid}/results", GetResults);
    }

    // Doesn't stop when the client disconnects: the AI calls are already paid for, so the result is saved anyway.
    private static async Task<IResult> Create(
        CreateInterviewRequest request, ClaimsPrincipal principal, AppDbContext db, InterviewGenerator generator,
        ResumeProfiles profiles, IOptions<InterviewOptions> options, ILogger<InterviewGenerator> logger)
    {
        Job? job = null;
        if (request.JobId is { } jobId)
        {
            job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(job => job.Id == jobId);
            if (job is null)
            {
                return ApiResults.Error("This job was not found. It may have been taken down.", StatusCodes.Status404NotFound);
            }
        }

        var jobTitle = CleanTitle(job?.Title ?? request.JobTitle ?? "");
        if (job is not null && jobTitle.Length > MaxJobTitleLength)
        {
            jobTitle = jobTitle[..(MaxJobTitleLength - 1)].TrimEnd() + "…";
        }

        if (jobTitle.Length is 0 or > MaxJobTitleLength || jobTitle.Any(char.IsControl))
        {
            return ApiResults.Error($"Enter a job title of at most {MaxJobTitleLength} characters.", StatusCodes.Status400BadRequest);
        }

        var description = job is not null
            ? JobText.Shorten(job.DescriptionText)
            : HtmlText.Clean(request.JobDescription ?? "");
        if (description.Length > JobText.MaxDescriptionLength)
        {
            return ApiResults.Error(
                $"The job description is longer than {JobText.MaxDescriptionLength:N0} characters.",
                StatusCodes.Status400BadRequest);
        }

        var userId = principal.GetUserId();
        var resumeText = await db.Resumes
            .Where(resume => resume.Id == request.ResumeId && resume.UserId == userId)
            .Select(resume => resume.ExtractedText)
            .SingleOrDefaultAsync();
        if (resumeText is null)
        {
            return ApiResults.Error("Resume not found.", StatusCodes.Status404NotFound);
        }

        var interview = new Interview
        {
            UserId = userId,
            ResumeId = request.ResumeId,
            JobTitle = jobTitle,
            JobId = job?.Id,
            JobDescription = description == "" ? null : description,
            Status = InterviewStatus.Generating,
            CreatedAt = DateTime.UtcNow,
        };
        if (!await TryReserveAsync(db, interview))
        {
            return ApiResults.Error($"You can create {DailyLimit} interviews per 24 hours. Please try again later.",
                StatusCodes.Status429TooManyRequests);
        }

        try
        {
            JobContext? context = null;
            if (interview.JobDescription is not null)
            {
                var asked = job?.Skills ?? SkillCatalog.Find($"{jobTitle}\n{description}");
                var known = (await profiles.GetAsync(request.ResumeId, resumeText)).Skills;
                context = new JobContext(interview.JobDescription, [.. asked.Intersect(known)], [.. asked.Except(known)]);
            }

            var analysis = await generator.AnalyzeResumeAsync(resumeText, jobTitle, context);
            var topics = await generator.PlanAsync(analysis, resumeText, jobTitle, context);

            interview.AnalysisJson = JsonSerializer.Serialize(analysis, StructuredLlm.JsonOptions);
            interview.Questions = [.. topics.Select((topic, index) => new Question
            {
                Order = index + 1,
                TopicIndex = index,
                Text = topic.Question,
                Type = topic.Type,
                KeyAnswer = topic.KeyAnswer,
                Rubric = topic.Rubric,
            })];
            interview.Status = InterviewStatus.Ready;
            await db.SaveChangesAsync();
        }
        catch (LlmUnavailableException e)
        {
            // Not the user's fault, so it doesn't count towards their limit.
            await db.Interviews.Where(i => i.Id == interview.Id).ExecuteDeleteAsync();
            return ApiResults.Error(e.Message, StatusCodes.Status503ServiceUnavailable);
        }
        catch (InvalidLlmOutputException e)
        {
            // This does count: otherwise a resume that breaks the output could trigger unlimited AI calls.
            logger.LogError("Interview generation failed twice: {Reason}", e.Message);
            interview.Status = InterviewStatus.Failed;
            await db.SaveChangesAsync();
            return ApiResults.Error("The AI returned an unusable result twice. Please try again.", StatusCodes.Status502BadGateway);
        }

        return Results.Created($"/api/interviews/{interview.Id}", await FindAsync(db, interview.Id, userId, options.Value));
    }

    private static Task<List<InterviewListItem>> List(ClaimsPrincipal principal, AppDbContext db)
    {
        var userId = principal.GetUserId();
        return db.Interviews
            .Where(i => i.UserId == userId && i.AnalysisJson != null)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new InterviewListItem(i.Id, i.JobTitle, i.Status.ToApiName(), i.CreatedAt, i.OverallScore,
                i.Job == null ? null : new InterviewJob(i.Job.Id, i.Job.Company.Name, i.Job.Title, i.Job.Url)))
            .ToListAsync();
    }

    private static async Task<IResult> Get(
        Guid id, ClaimsPrincipal principal, AppDbContext db, IOptions<InterviewOptions> options)
    {
        var interview = await FindAsync(db, id, principal.GetUserId(), options.Value);
        return interview is null ? Results.NotFound() : Results.Ok(interview);
    }

    private static async Task<IResult> GetResults(Guid id, ClaimsPrincipal principal, AppDbContext db)
    {
        var userId = principal.GetUserId();
        var interview = await db.Interviews.AsNoTracking()
            .Include(i => i.Job!.Company)
            .SingleOrDefaultAsync(i => i.Id == id && i.UserId == userId && i.AnalysisJson != null);
        if (interview is null)
        {
            return Results.NotFound();
        }

        // Checked before anything below is loaded: the results include the key answers.
        if (interview.Status != InterviewStatus.Completed)
        {
            return ApiResults.Error("The results are not available yet.", StatusCodes.Status409Conflict);
        }

        var questions = await db.Questions.AsNoTracking().Include(question => question.Answer)
            .Where(question => question.InterviewId == id)
            .OrderBy(question => question.Order)
            .ToListAsync();
        return Results.Ok(new InterviewResults(
            interview.Id,
            interview.JobTitle,
            interview.CreatedAt,
            JsonSerializer.Deserialize<InterviewSummary>(interview.SummaryJson!, StructuredLlm.JsonOptions)!,
            [.. questions.Select(q => new QuestionResult(
                q.Order, q.Type.ToApiName(), q.Text, q.Answer!.Text, q.Answer.TimedOut, q.Answer.Score!.Value,
                q.Answer.Feedback!, q.Answer.Strengths, q.Answer.Missing, q.KeyAnswer, q.TopicIndex, q.IsFollowUp))],
            GetJob(interview)));
    }

    /// <summary>Saves the interview unless the user reached the daily limit.</summary>
    private static async Task<bool> TryReserveAsync(AppDbContext db, Interview interview)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Locks the user's row, so parallel requests can't all pass the check before any of them is saved.
        await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Users" WHERE "Id" = {interview.UserId} FOR UPDATE""");

        var since = DateTime.UtcNow.AddDays(-1);
        if (await db.Interviews.CountAsync(i => i.UserId == interview.UserId && i.CreatedAt > since) >= DailyLimit)
        {
            return false;
        }

        db.Interviews.Add(interview);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>Loads a generated interview of this user, with only what the client may see.</summary>
    private static async Task<InterviewResponse?> FindAsync(
        AppDbContext db, Guid id, Guid userId, InterviewOptions options)
    {
        var interview = await db.Interviews.AsNoTracking()
            .Include(i => i.Job!.Company)
            .SingleOrDefaultAsync(i => i.Id == id && i.UserId == userId && i.AnalysisJson != null);
        return interview is null
            ? null
            : new InterviewResponse(
                interview.Id,
                interview.JobTitle,
                interview.Status.ToApiName(),
                interview.CreatedAt,
                JsonSerializer.Deserialize<CvAnalysis>(interview.AnalysisJson!, StructuredLlm.JsonOptions)!,
                InterviewGenerator.MaxQuestionCount,
                options.SecondsPerQuestion,
                GetJob(interview));
    }

    private static InterviewJob? GetJob(Interview interview) => interview.Job is { } job
        ? new InterviewJob(job.Id, job.Company.Name, job.Title, job.Url)
        : null;

    /// <summary>Turns line breaks, tabs and repeated spaces into single spaces.</summary>
    private static string CleanTitle(string title) =>
        string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
