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

    public Func<string> Questions { get; set; } = () => QuestionsJson();

    public Func<string> Evaluation { get; set; } = () => EvaluationJson();

    public Func<string> Summary { get; set; } = () => SummaryJson();

    public static string ValidAnalysis { get; } = JsonSerializer.Serialize(new
    {
        skills = new[] { "C#", "TypeScript" },
        experienceLevel = "Mid-level",
        matchingKeywords = new[] { "PostgreSQL" },
        missingKeywords = new[] { "Kubernetes" },
        summary = "You are a good fit for this job.",
    });

    public static string QuestionsJson(int count = 10, string keyAnswer = KeyAnswer, string lastType = "resume") =>
        JsonSerializer.Serialize(new
        {
            questions = Enumerable.Range(1, count).Select(number => new
            {
                text = $"Question {number}?",
                type = number == count ? lastType : number % 2 == 0 ? "technical" : "behavioral",
                keyAnswer,
                rubric = Rubric,
            }),
        });

    public static string EvaluationJson(int score = 7) => JsonSerializer.Serialize(new
    {
        score,
        strengths = new[] { "Clear structure" },
        missing = new[] { "A concrete example" },
        feedback = "You explained it well.",
    });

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
            "question-generator" => Questions(),
            "answer-evaluator" => Evaluation(),
            "interview-summary" => Summary(),
            _ => throw new ArgumentException($"Unknown prompt {request.PromptName}"),
        });
    }
}
