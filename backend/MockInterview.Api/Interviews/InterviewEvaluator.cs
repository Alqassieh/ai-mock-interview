using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Interviews;

public record AnswerEvaluation(int Score, string[] Strengths, string[] Missing, string Feedback);

/// <summary>One evaluation per question of the topic, in order.</summary>
public record TopicEvaluation(AnswerEvaluation[] Evaluations);

public record InterviewSummary(int OverallScore, string Summary, string[] Strengths, string[] Improvements);

public class InterviewEvaluator(AppDbContext db, StructuredLlm llm, ILogger<InterviewEvaluator> logger)
{
    public const int MaxScore = 10;

    private static readonly AnswerEvaluation Unanswered = new(0, [], [], "You didn't answer this question.");

    /// <summary>
    /// Evaluates every finished topic that has no scores yet and, once all questions are answered,
    /// completes the interview. Work that is already done is skipped, so it can be called at any time.
    /// </summary>
    /// <exception cref="LlmUnavailableException">Trying again later may help.</exception>
    /// <exception cref="InvalidLlmOutputException">The interview can't be completed.</exception>
    public async Task EvaluateAsync(Guid interviewId)
    {
        var interview = await db.Interviews.AsNoTracking().SingleOrDefaultAsync(i => i.Id == interviewId);
        if (interview?.Status is not (InterviewStatus.InProgress or InterviewStatus.Evaluating))
        {
            return;
        }

        var questions = await db.Questions.AsNoTracking().Include(question => question.Answer)
            .Where(question => question.InterviewId == interviewId)
            .OrderBy(question => question.Order)
            .ToListAsync();

        // While the latest topic is open, its answer may still get a follow-up, and they are evaluated together.
        var latestTopic = questions.Where(question => question.Answer is not null)
            .Max(question => (int?)question.TopicIndex);
        var pending = questions.GroupBy(question => question.TopicIndex)
            .Where(topic => interview.Status == InterviewStatus.Evaluating || topic.Key < latestTopic)
            .Where(topic => topic.Any(question => question.Answer!.Score is null));

        InvalidLlmOutputException? failure = null;
        foreach (var topic in pending)
        {
            try
            {
                Question[] thread = [.. topic];
                await SaveAsync(thread, await EvaluateAsync(thread, interview.JobTitle));
            }
            catch (InvalidLlmOutputException e)
            {
                logger.LogError("Evaluating a topic failed twice: {Reason}", e.Message);
                failure = e;
            }
        }

        // While the interview is in progress, a failed topic gets another chance after the next one.
        if (interview.Status == InterviewStatus.Evaluating)
        {
            if (failure is not null)
            {
                throw failure;
            }

            await CompleteAsync(interview);
        }
    }

    /// <param name="thread">The main question, and the follow-up if there is one.</param>
    private async Task<AnswerEvaluation[]> EvaluateAsync(Question[] thread, string jobTitle)
    {
        if (thread.All(IsBlank))
        {
            return [.. thread.Select(_ => Unanswered)];
        }

        var main = thread[0];
        var followUp = thread.ElementAtOrDefault(1);
        var evaluation = await llm.GenerateAsync<TopicEvaluation>(
            "answer-evaluator",
            new Dictionary<string, string>
            {
                ["jobTitle"] = jobTitle,
                ["questionCount"] = thread.Length.ToString(),
                ["question"] = main.Text,
                ["keyAnswer"] = main.KeyAnswer,
                ["rubric"] = main.Rubric,
                ["answer"] = main.Answer!.Text,
                ["followUpQuestion"] = followUp?.Text ?? "(none)",
                ["followUpKeyAnswer"] = followUp?.KeyAnswer ?? "(none)",
                ["followUpRubric"] = followUp?.Rubric ?? "(none)",
                ["followUpAnswer"] = followUp?.Answer!.Text ?? "(none)",
            },
            result =>
            {
                StructuredLlm.Require(result.Evaluations.Length == thread.Length,
                    $"Expected {thread.Length} evaluations, got {result.Evaluations.Length}.");
                foreach (var item in result.Evaluations)
                {
                    StructuredLlm.Require(item?.Score is >= 0 and <= MaxScore, "A score is missing or out of range.");
                    string[] texts = [item!.Feedback, .. item.Strengths, .. item.Missing];
                    StructuredLlm.Require(texts.All(StructuredLlm.IsUsable), "The evaluation has empty fields.");
                }
            });
        return [.. thread.Zip(evaluation.Evaluations, (question, item) => IsBlank(question) ? Unanswered : item)];
    }

    private static bool IsBlank(Question question) => string.IsNullOrWhiteSpace(question.Answer!.Text);

    private async Task SaveAsync(Question[] thread, AnswerEvaluation[] evaluations)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var (question, evaluation) in thread.Zip(evaluations))
        {
            await db.Answers.Where(answer => answer.Id == question.Answer!.Id).ExecuteUpdateAsync(set => set
                .SetProperty(answer => answer.Score, evaluation.Score)
                .SetProperty(answer => answer.Feedback, evaluation.Feedback)
                .SetProperty(answer => answer.Strengths, evaluation.Strengths)
                .SetProperty(answer => answer.Missing, evaluation.Missing));
        }

        await transaction.CommitAsync();
    }

    private async Task CompleteAsync(Interview interview)
    {
        var answers = await db.Answers
            .Where(answer => answer.Question.InterviewId == interview.Id)
            .OrderBy(answer => answer.Question.Order)
            .Select(answer => new
            {
                answer.Question.TopicIndex,
                answer.Question.IsFollowUp,
                Question = answer.Question.Text,
                answer.Question.Type,
                Score = answer.Score!.Value,
                answer.Feedback,
                answer.Strengths,
                answer.Missing,
            })
            .ToListAsync();

        // Every topic counts the same, whether it had a follow-up or not.
        var average = (int)Math.Round(
            answers.GroupBy(answer => answer.TopicIndex).Average(topic => topic.Average(answer => answer.Score)),
            MidpointRounding.AwayFromZero);

        var summary = await llm.GenerateAsync<InterviewSummary>(
            "interview-summary",
            new Dictionary<string, string>
            {
                ["jobTitle"] = interview.JobTitle,
                ["averageScore"] = average.ToString(),
                ["evaluations"] = JsonSerializer.Serialize(answers, StructuredLlm.JsonOptions),
            },
            summary =>
            {
                StructuredLlm.Require(summary.Strengths.Length <= 3 && summary.Improvements.Length is >= 1 and <= 3,
                    "The summary has the wrong number of strengths or improvements.");
                string[] texts = [summary.Summary, .. summary.Strengths, .. summary.Improvements];
                StructuredLlm.Require(texts.All(StructuredLlm.IsUsable), "The summary has empty fields.");
            });

        // The model may weigh the questions, but the result has to stay plausible given the scores shown below it.
        var overallScore = Math.Clamp(
            summary.OverallScore, Math.Max(0, average - 1), Math.Min(MaxScore, average + 1));
        var summaryJson = JsonSerializer.Serialize(
            summary with { OverallScore = overallScore }, StructuredLlm.JsonOptions);
        await db.Interviews.Where(i => i.Id == interview.Id).ExecuteUpdateAsync(set => set
            .SetProperty(i => i.Status, InterviewStatus.Completed)
            .SetProperty(i => i.OverallScore, overallScore)
            .SetProperty(i => i.SummaryJson, summaryJson));
    }
}
