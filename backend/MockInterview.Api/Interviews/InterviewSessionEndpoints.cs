using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;

namespace MockInterview.Api.Interviews;

public record CurrentQuestionResponse(
    int Order, int QuestionCount, string Text, string Type, int SecondsPerQuestion, double SecondsLeft);

public record SubmitAnswerRequest(int Order, string? Text);

public record SubmitAnswerResponse(string Status);

/// <summary>
/// Answering the questions. The server decides which question is current and how much time is left;
/// the client can only submit an answer to the question it was given.
/// </summary>
public static class InterviewSessionEndpoints
{
    private const int MaxAnswerLength = 5000;

    // For the auto-submitted answer to arrive, and for small differences in timing.
    private static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(10);

    public static void MapInterviewSessionEndpoints(this WebApplication app)
    {
        var interview = app.MapGroup("/api/interviews/{id:guid}").RequireAuthorization();
        interview.MapGet("/current", GetCurrentQuestion);
        interview.MapPost("/answers", SubmitAnswer);
        interview.MapPost("/retry-evaluation", RetryEvaluation);
    }

    private static async Task<IResult> GetCurrentQuestion(
        Guid id, ClaimsPrincipal principal, AppDbContext db, IOptions<InterviewOptions> options)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var interview = await LockAsync(db, id, principal.GetUserId());
        if (interview is null)
        {
            return Results.NotFound();
        }

        if (interview.Status is not (InterviewStatus.Ready or InterviewStatus.InProgress))
        {
            return AllAnswered();
        }

        var now = DateTime.UtcNow;
        var question = await FindCurrentAsync(db, id);
        if (question.Answer is null)
        {
            // The clock starts now, and keeps running when the page is reloaded.
            question.Answer = new Answer { ServedAt = now };
            interview.Status = InterviewStatus.InProgress;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var limit = options.Value.SecondsPerQuestion;
        var secondsLeft = Math.Max(0, limit - (now - question.Answer.ServedAt).TotalSeconds);
        return Results.Ok(new CurrentQuestionResponse(
            question.Order, InterviewGenerator.QuestionCount, question.Text, question.Type.ToApiName(),
            limit, secondsLeft));
    }

    private static async Task<IResult> SubmitAnswer(
        Guid id, SubmitAnswerRequest request, ClaimsPrincipal principal, AppDbContext db, EvaluationQueue queue,
        IOptions<InterviewOptions> options)
    {
        // Postgres can't store NUL characters.
        var text = (request.Text ?? "").Replace("\0", "").Trim();
        if (text.Length > MaxAnswerLength)
        {
            return ApiResults.Error(
                $"The answer is longer than {MaxAnswerLength} characters.", StatusCodes.Status400BadRequest);
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var interview = await LockAsync(db, id, principal.GetUserId());
        if (interview is null)
        {
            return Results.NotFound();
        }

        if (interview.Status is not (InterviewStatus.Ready or InterviewStatus.InProgress))
        {
            return AllAnswered();
        }

        var question = await FindCurrentAsync(db, id);
        if (question.Answer is not { } answer || question.Order != request.Order)
        {
            return ApiResults.Error(
                "This is not the current question. Reload the page to continue.", StatusCodes.Status409Conflict);
        }

        var now = DateTime.UtcNow;
        var elapsed = now - answer.ServedAt;
        var limit = TimeSpan.FromSeconds(options.Value.SecondsPerQuestion);

        // Running out of time without an answer is fine, skipping a question isn't.
        if (text.Length == 0 && elapsed < limit - TimeSpan.FromSeconds(1))
        {
            return ApiResults.Error("Write an answer first.", StatusCodes.Status400BadRequest);
        }

        answer.Text = text;
        answer.SubmittedAt = now;
        answer.TimedOut = elapsed > limit + GracePeriod;
        if (question.Order == InterviewGenerator.QuestionCount)
        {
            interview.Status = InterviewStatus.Evaluating;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        queue.Enqueue(id);

        return Results.Ok(new SubmitAnswerResponse(interview.Status.ToApiName()));
    }

    private static async Task<IResult> RetryEvaluation(
        Guid id, ClaimsPrincipal principal, AppDbContext db, EvaluationQueue queue)
    {
        var userId = principal.GetUserId();
        var updated = await db.Interviews
            .Where(i => i.Id == id && i.UserId == userId && i.Status == InterviewStatus.EvaluationFailed)
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.Status, InterviewStatus.Evaluating));
        if (updated == 0)
        {
            return Results.NotFound();
        }

        queue.Enqueue(id);
        return Results.NoContent();
    }

    /// <summary>
    /// Loads the user's interview and locks it until the transaction ends, so that parallel requests
    /// (two tabs, a double click) are handled one after the other.
    /// </summary>
    private static async Task<Interview?> LockAsync(AppDbContext db, Guid id, Guid userId)
    {
        var interviews = await db.Interviews.FromSql($"""
            SELECT * FROM "Interviews"
            WHERE "Id" = {id} AND "UserId" = {userId} AND "AnalysisJson" IS NOT NULL
            FOR UPDATE
            """).ToListAsync();
        return interviews.SingleOrDefault();
    }

    private static Task<Question> FindCurrentAsync(AppDbContext db, Guid interviewId) =>
        db.Questions.Include(question => question.Answer)
            .Where(question => question.InterviewId == interviewId && question.Answer!.SubmittedAt == null)
            .OrderBy(question => question.Order)
            .FirstAsync();

    private static IResult AllAnswered() =>
        ApiResults.Error("All questions of this interview are answered.", StatusCodes.Status409Conflict);
}
