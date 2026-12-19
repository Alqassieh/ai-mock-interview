using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Interviews;

public record AnswerEvaluation(int Score, string[] Strengths, string[] Missing, string Feedback);

public record InterviewSummary(int OverallScore, string Summary, string[] Strengths, string[] Improvements);

public class InterviewEvaluator(AppDbContext db, StructuredLlm llm, ILogger<InterviewEvaluator> logger)
{
    public const int MaxScore = 10;

    /// <summary>
    /// Evaluates every submitted answer that has no score yet and, once all questions are answered,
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

        var pending = await db.Answers.AsNoTracking().Include(answer => answer.Question)
            .Where(answer => answer.Question.InterviewId == interviewId
                && answer.SubmittedAt != null && answer.Score == null)
            .OrderBy(answer => answer.Question.Order)
            .ToListAsync();
        InvalidLlmOutputException? failure = null;
        foreach (var answer in pending)
        {
            try
            {
                await SaveAsync(answer.Id, await EvaluateAsync(answer, interview.JobTitle));
            }
            catch (InvalidLlmOutputException e)
            {
                logger.LogError("Evaluating an answer failed twice: {Reason}", e.Message);
                failure = e;
            }
        }

        // While the interview is in progress, a failed answer gets another chance after the next one is submitted.
        if (interview.Status == InterviewStatus.Evaluating)
        {
            if (failure is not null)
            {
                throw failure;
            }

            await CompleteAsync(interview);
        }
    }

    private async Task<AnswerEvaluation> EvaluateAsync(Answer answer, string jobTitle)
    {
        if (string.IsNullOrWhiteSpace(answer.Text))
        {
            return new AnswerEvaluation(0, [], [], "You didn't answer this question.");
        }

        return await llm.GenerateAsync<AnswerEvaluation>(
            "answer-evaluator",
            new Dictionary<string, string>
            {
                ["jobTitle"] = jobTitle,
                ["question"] = answer.Question.Text,
                ["keyAnswer"] = answer.Question.KeyAnswer,
                ["rubric"] = answer.Question.Rubric,
                ["answer"] = answer.Text,
            },
            evaluation =>
            {
                StructuredLlm.Require(evaluation.Score is >= 0 and <= MaxScore, "The score is out of range.");
                string[] texts = [evaluation.Feedback, .. evaluation.Strengths, .. evaluation.Missing];
                StructuredLlm.Require(texts.All(StructuredLlm.IsUsable), "The evaluation has empty fields.");
            });
    }

    private Task SaveAsync(Guid answerId, AnswerEvaluation evaluation) =>
        db.Answers.Where(answer => answer.Id == answerId).ExecuteUpdateAsync(set => set
            .SetProperty(answer => answer.Score, evaluation.Score)
            .SetProperty(answer => answer.Feedback, evaluation.Feedback)
            .SetProperty(answer => answer.Strengths, evaluation.Strengths)
            .SetProperty(answer => answer.Missing, evaluation.Missing));

    private async Task CompleteAsync(Interview interview)
    {
        var answers = await db.Answers
            .Where(answer => answer.Question.InterviewId == interview.Id)
            .OrderBy(answer => answer.Question.Order)
            .Select(answer => new
            {
                Question = answer.Question.Text,
                answer.Question.Type,
                Score = answer.Score!.Value,
                answer.Feedback,
                answer.Strengths,
                answer.Missing,
            })
            .ToListAsync();
        var average = (int)Math.Round(answers.Average(answer => answer.Score), MidpointRounding.AwayFromZero);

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
