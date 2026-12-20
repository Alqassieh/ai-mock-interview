using System.Collections.Concurrent;
using System.Text.Json;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Tests;

/// <summary>Answers with valid JSON unless a test replaces <see cref="Analysis"/> or one of the other answers.</summary>
public class FakeLlmClient : ILlmClient
{
    public const string KeyAnswer = "SECRET-KEY-ANSWER";
    public const string Rubric = "SECRET-RUBRIC";

    public ConcurrentQueue<LlmRequest> Requests { get; } = new();

    public Func<string> Analysis { get; set; } = () => ValidAnalysis;

    public Func<string> Plan { get; set; } = () => PlanJson();

    public Func<string> Interviewer { get; set; } = () => NextTopicJson;

    public Func<LlmRequest, string> Evaluation { get; set; } = ValidEvaluation;

    public Func<string> Summary { get; set; } = () => SummaryJson();

    public Func<string> Fit { get; set; } = () => FitJson();

    public static string FitJson(string summary = "You fit this job well.", int gaps = 1) => JsonSerializer.Serialize(new
    {
        summary,
        strengths = new[] { "C#" },
        gaps = Enumerable.Repeat("Kubernetes", gaps),
        experience = new { asked = "3+ years", yours = "About 2 years", verdict = "Slightly below" },
        resumeTips = new[] { "Put the billing migration first." },
    });

    public static string ValidAnalysis { get; } = JsonSerializer.Serialize(new
    {
        skills = new[] { "C#", "TypeScript" },
        experienceLevel = "Mid-level",
        matchingKeywords = new[] { "PostgreSQL" },
        missingKeywords = new[] { "Kubernetes" },
        summary = "You are a good fit for this job.",
    });

    public static string PlanJson(int count = 7, string keyAnswer = KeyAnswer, string lastType = "resume") =>
        JsonSerializer.Serialize(new
        {
            topics = Enumerable.Range(1, count).Select(number => new
            {
                question = $"Question {number}?",
                type = number == count ? lastType : number % 2 == 0 ? "technical" : "behavioral",
                keyAnswer,
                rubric = Rubric,
            }),
        });

    public const string NextTopicJson = """{"decision":"next_topic","reason":"The answer was complete."}""";

    public static string FollowUpJson(
        string text = "Follow-up?", string keyAnswer = KeyAnswer, string rubric = Rubric,
        string decision = "follow_up", string reason = "The answer was vague.") =>
        JsonSerializer.Serialize(new { decision, reason, followUp = new { text, keyAnswer, rubric } });

    /// <param name="scores">One per question of the topic.</param>
    public static string EvaluationJson(params int[] scores) => JsonSerializer.Serialize(new
    {
        evaluations = scores.Select(score => new
        {
            score,
            strengths = new[] { "Clear structure" },
            missing = new[] { "A concrete example" },
            feedback = "You explained it well.",
        }),
    });

    public static string ValidEvaluation(LlmRequest request) =>
        HasFollowUp(request) ? EvaluationJson(7, 7) : EvaluationJson(7);

    public static bool HasFollowUp(LlmRequest evaluation) => !evaluation.Input.Contains("(none)");

    public static string SummaryJson(int overallScore = 7) => JsonSerializer.Serialize(new
    {
        overallScore,
        summary = "You did well overall.",
        strengths = new[] { "Clear communication" },
        improvements = new[] { "Give more examples" },
    });

    public Task<string> GenerateJsonAsync(LlmRequest request)
    {
        Requests.Enqueue(request);
        return Task.FromResult(request.PromptName switch
        {
            "cv-analyzer" => Analysis(),
            "interview-planner" or "job-interview-planner" => Plan(),
            "interviewer" => Interviewer(),
            "answer-evaluator" => Evaluation(request),
            "interview-summary" => Summary(),
            "job-fit" => Fit(),
            _ => throw new ArgumentException($"Unknown prompt {request.PromptName}"),
        });
    }
}
