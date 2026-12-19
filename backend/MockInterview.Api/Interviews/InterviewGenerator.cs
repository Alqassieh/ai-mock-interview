using System.Text.Json;
using MockInterview.Api.Data;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Interviews;

public record CvAnalysis(
    string[] Skills, string ExperienceLevel, string[] MatchingKeywords, string[] MissingKeywords, string Summary);

public record GeneratedQuestion(string Text, QuestionType Type, string KeyAnswer, string Rubric);

public record GeneratedQuestions(GeneratedQuestion[] Questions);

public class InterviewGenerator(StructuredLlm llm)
{
    public const int QuestionCount = 10;

    public Task<CvAnalysis> AnalyzeResumeAsync(string resumeText, string jobTitle) =>
        llm.GenerateAsync<CvAnalysis>(
            "cv-analyzer",
            new Dictionary<string, string> { ["resumeText"] = resumeText, ["jobTitle"] = jobTitle },
            Validate);

    public async Task<GeneratedQuestion[]> GenerateQuestionsAsync(CvAnalysis analysis, string jobTitle)
    {
        var analysisJson = JsonSerializer.Serialize(analysis, StructuredLlm.JsonOptions);
        var generated = await llm.GenerateAsync<GeneratedQuestions>(
            "question-generator",
            new Dictionary<string, string> { ["analysis"] = analysisJson, ["jobTitle"] = jobTitle },
            Validate);
        return generated.Questions;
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

    private static void Validate(GeneratedQuestions generated)
    {
        var questions = generated.Questions;
        StructuredLlm.Require(questions.Length == QuestionCount,
            $"Expected {QuestionCount} questions, got {questions.Length}.");
        StructuredLlm.Require(questions.All(question => question is not null
            && StructuredLlm.IsUsable(question.Text) && StructuredLlm.IsUsable(question.KeyAnswer)
            && StructuredLlm.IsUsable(question.Rubric)), "A question has empty fields.");
        StructuredLlm.Require(
            questions.Select(question => question.Type).Distinct().Count() == Enum.GetValues<QuestionType>().Length,
            "Not every question type is included.");
    }
}
