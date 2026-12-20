using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;

namespace MockInterview.Api.Interviews;

// QuestionCount is the most questions this interview can still end up with.
public record CurrentQuestionResponse(
    int Order, int QuestionCount, string Text, string Type, bool IsFollowUp, int SecondsPerQuestion,
    double SecondsLeft);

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
        Guid id, ClaimsPrincipal principal, AppDbContext db, EvaluationQueue queue,
        IOptions<InterviewOptions> options)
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
        if (question is null)
        {
            // The last answer was saved, but the process stopped before the interview moved on.
            interview.Status = InterviewStatus.Evaluating;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            queue.Enqueue(id);
            return AllAnswered();
        }

        var progress = await GetProgressAsync(db, question);
        if (question.Answer is null)
        {
            // The clock starts now, and keeps running when the page is reloaded.
            question.Answer = new Answer { ServedAt = now };
            interview.Status = InterviewStatus.InProgress;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            // Showing a new topic closes the previous one, so now it can be evaluated.
            if (question.TopicIndex > 0 && !question.IsFollowUp)
            {
                queue.Enqueue(id);
            }
        }

        // Every topic from here on, including this one, can still get one follow-up.
        var topicsOpen = progress.TopicsRemaining + (question.IsFollowUp ? 0 : 1);
        var questionCount = question.Order + progress.TopicsRemaining + Math.Min(progress.FollowUpsLeft, topicsOpen);
        var limit = options.Value.SecondsPerQuestion;
        var secondsLeft = Math.Max(0, limit - (now - question.Answer.ServedAt).TotalSeconds);
        return Results.Ok(new CurrentQuestionResponse(
            question.Order, questionCount, question.Text, question.Type.ToApiName(), question.IsFollowUp,
            limit, secondsLeft));
    }

    private static async Task<IResult> SubmitAnswer(
        Guid id, SubmitAnswerRequest request, ClaimsPrincipal principal, AppDbContext db, EvaluationQueue queue,
        Interviewer interviewer, IOptions<InterviewOptions> options)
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
        if (question?.Answer is not { } answer || question.Order != request.Order)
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
        var progress = await GetProgressAsync(db, question);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        // Not inside a transaction: this can take seconds, and the answer should be safe whatever happens.
        var followUp = await interviewer.DecideAsync(interview, question, text, progress);
        var status = await MoveOnAsync(db, queue, interview, question, followUp);
        return Results.Ok(new SubmitAnswerResponse(status.ToApiName()));
    }

    /// <summary>Adds the follow-up, if any, and ends the interview if there is no question left.</summary>
    private static async Task<InterviewStatus> MoveOnAsync(
        AppDbContext db, EvaluationQueue queue, Interview answered, Question question, FollowUpQuestion? followUp)
    {
        db.ChangeTracker.Clear(); // what was loaded before the decision may be outdated
        await using var transaction = await db.Database.BeginTransactionAsync();
        var interview = await LockAsync(db, answered.Id, answered.UserId);
        if (interview?.Status != InterviewStatus.InProgress)
        {
            return interview?.Status ?? answered.Status;
        }

        // If another tab already got the next question during the decision, it is too late for a follow-up.
        var next = await FindCurrentAsync(db, interview.Id);
        if (followUp is not null && next?.Answer is null)
        {
            await InsertFollowUpAsync(db, question, followUp);
        }
        else if (next is null)
        {
            interview.Status = InterviewStatus.Evaluating;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        if (interview.Status == InterviewStatus.Evaluating)
        {
            queue.Enqueue(interview.Id);
        }

        return interview.Status;
    }

    private static async Task InsertFollowUpAsync(AppDbContext db, Question parent, FollowUpQuestion followUp)
    {
        // Make room. Postgres checks the unique index row by row, so the numbers go through unused negative ones.
        var later = db.Questions.Where(q => q.InterviewId == parent.InterviewId && q.Order > parent.Order);
        await later.ExecuteUpdateAsync(set => set.SetProperty(q => q.Order, q => -q.Order - 1));
        await db.Questions.Where(q => q.InterviewId == parent.InterviewId && q.Order < 0)
            .ExecuteUpdateAsync(set => set.SetProperty(q => q.Order, q => -q.Order));

        db.Questions.Add(new Question
        {
            InterviewId = parent.InterviewId,
            Order = parent.Order + 1,
            TopicIndex = parent.TopicIndex,
            IsFollowUp = true,
            ParentQuestionId = parent.Id,
            Type = parent.Type,
            Text = followUp.Text,
            KeyAnswer = followUp.KeyAnswer,
            Rubric = followUp.Rubric,
        });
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

    /// <summary>The first unanswered question, or null if there is none.</summary>
    private static Task<Question?> FindCurrentAsync(AppDbContext db, Guid interviewId) =>
        db.Questions.Include(question => question.Answer)
            .Where(question => question.InterviewId == interviewId && question.Answer!.SubmittedAt == null)
            .OrderBy(question => question.Order)
            .FirstOrDefaultAsync();

    private static async Task<InterviewProgress> GetProgressAsync(AppDbContext db, Question current)
    {
        var questions = db.Questions.Where(q => q.InterviewId == current.InterviewId);
        return new InterviewProgress(
            FollowUpsUsed: await questions.CountAsync(q => q.IsFollowUp),
            QuestionsRemaining: InterviewGenerator.MaxQuestionCount - current.Order,
            TopicsRemaining: await questions.CountAsync(q => q.Order > current.Order));
    }

    private static IResult AllAnswered() =>
        ApiResults.Error("All questions of this interview are answered.", StatusCodes.Status409Conflict);
}
