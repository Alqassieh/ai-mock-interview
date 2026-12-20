using System.Text.Json;
using MockInterview.Api.Data;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Interviews;

public record CvAnalysis(
    string[] Skills, string ExperienceLevel, string[] MatchingKeywords, string[] MissingKeywords, string Summary);

public record PlannedTopic(string Question, QuestionType Type, string KeyAnswer, string Rubric);

public record InterviewPlan(PlannedTopic[] Topics);

public class InterviewGenerator(StructuredLlm llm)
{
    public const int TopicCount = 7;

    /// <summary>The most questions an interview can have, including follow-ups.</summary>
    public const int MaxQuestionCount = 10;

    public Task<CvAnalysis> AnalyzeResumeAsync(string resumeText, string jobTitle) =>
        llm.GenerateAsync<CvAnalysis>(
            "cv-analyzer",
            new Dictionary<string, string> { ["resumeText"] = resumeText, ["jobTitle"] = jobTitle },
            Validate);

    public async Task<PlannedTopic[]> PlanAsync(CvAnalysis analysis, string jobTitle)
    {
        var analysisJson = JsonSerializer.Serialize(analysis, StructuredLlm.JsonOptions);
        var plan = await llm.GenerateAsync<InterviewPlan>(
            "interview-planner",
            new Dictionary<string, string> { ["analysis"] = analysisJson, ["jobTitle"] = jobTitle },
            Validate);
        return plan.Topics;
    }

    private static void Validate(CvAnalysis analysis)
    {
        // The keyword lists may be empty, e.g. when nothing in the resume matches the job.
        string[] texts =
        [
            analysis.ExperienceLevel, analysis.Summary,
            .. analysis.Skills, .. analysis.MatchingKeywords, .. analysis.MissingKeywords,
        ];
        StructuredLlm.Require(texts.All(StructuredLlm.IsUsable), "The analysis has empty fields.");
    }

    private static void Validate(InterviewPlan plan)
    {
        var topics = plan.Topics;
        StructuredLlm.Require(topics.Length == TopicCount, $"Expected {TopicCount} topics, got {topics.Length}.");
        StructuredLlm.Require(topics.All(topic => topic is not null
            && StructuredLlm.IsUsable(topic.Question) && StructuredLlm.IsUsable(topic.KeyAnswer)
            && StructuredLlm.IsUsable(topic.Rubric)), "A topic has empty fields.");
        StructuredLlm.Require(
            topics.Select(topic => topic.Type).Distinct().Count() == Enum.GetValues<QuestionType>().Length,
            "Not every question type is included.");
    }
}
