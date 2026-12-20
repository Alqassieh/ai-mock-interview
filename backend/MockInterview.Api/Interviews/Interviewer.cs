using System.Text.Json.Serialization;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Interviews;

public enum InterviewerDecision
{
    [JsonStringEnumMemberName("follow_up")]
    FollowUp,

    [JsonStringEnumMemberName("next_topic")]
    NextTopic,
}

public record FollowUpQuestion(string Text, string KeyAnswer, string Rubric);

public record InterviewerOutput(InterviewerDecision Decision, string Reason, FollowUpQuestion? FollowUp = null);

/// <summary>Where the interview stands, not counting a follow-up to the current question.</summary>
public record InterviewProgress(int FollowUpsUsed, int QuestionsRemaining, int TopicsRemaining)
{
    /// <summary>How many more follow-ups fit without taking a question away from a topic.</summary>
    public int FollowUpsLeft => Math.Max(0, Math.Min(
        Interviewer.MaxFollowUps - FollowUpsUsed, QuestionsRemaining - TopicsRemaining));
}

/// <summary>Decides after an answer whether to ask a follow-up question.</summary>
public class Interviewer(StructuredLlm llm, ILogger<Interviewer> logger)
{
    public const int MaxFollowUps = 3;

    private const int MaxTextLength = 500;
    private const int MaxReasonLength = 1000;
    private const int MaxGradingLength = 3000;

    // The candidate is waiting for the next question.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Returns the follow-up to ask, or null to go to the next topic. The limits are enforced here and not left to
    /// the model, whose output the candidate may influence. If it has no usable answer, the interview just goes on.
    /// </summary>
    public async Task<FollowUpQuestion?> DecideAsync(
        Interview interview, Question question, string answer, InterviewProgress progress)
    {
        // Don't pay for a decision that is already made. There is also nothing to ask about a blank answer.
        if (question.IsFollowUp || progress.FollowUpsLeft == 0 || answer.Length == 0)
        {
            return null;
        }

        try
        {
            // The key answer and rubric are left out on purpose: what the model doesn't know,
            // an answer can't trick it into repeating in a follow-up.
            var output = await llm.GenerateAsync<InterviewerOutput>(
                "interviewer",
                new Dictionary<string, string>
                {
                    ["jobTitle"] = interview.JobTitle,
                    ["jobDescription"] = interview.JobDescription ?? JobText.None,
                    ["analysis"] = interview.AnalysisJson!,
                    ["type"] = question.Type.ToApiName(),
                    ["question"] = question.Text,
                    ["answer"] = answer,
                    ["followUpsUsed"] = progress.FollowUpsUsed.ToString(),
                    ["maxFollowUps"] = MaxFollowUps.ToString(),
                    ["questionsRemaining"] = progress.QuestionsRemaining.ToString(),
                    ["topicsRemaining"] = progress.TopicsRemaining.ToString(),
                },
                Validate).WaitAsync(Timeout);
            return output.Decision == InterviewerDecision.FollowUp ? output.FollowUp : null;
        }
        catch (Exception e) when (e is InvalidLlmOutputException or LlmUnavailableException or TimeoutException)
        {
            logger.LogWarning("No decision about a follow-up, going to the next topic: {Reason}", e.Message);
            return null;
        }
    }

    private static void Validate(InterviewerOutput output)
    {
        StructuredLlm.Require(IsValid(output.Reason, MaxReasonLength), "The reason is empty or too long.");
        if (output.Decision == InterviewerDecision.FollowUp)
        {
            StructuredLlm.Require(output.FollowUp is { } followUp
                && IsValid(followUp.Text, MaxTextLength)
                && IsValid(followUp.KeyAnswer, MaxGradingLength)
                && IsValid(followUp.Rubric, MaxGradingLength),
                "The follow-up is missing, or has empty or too long fields.");
        }
    }

    private static bool IsValid(string text, int maxLength) =>
        StructuredLlm.IsUsable(text) && text.Length <= maxLength;
}
