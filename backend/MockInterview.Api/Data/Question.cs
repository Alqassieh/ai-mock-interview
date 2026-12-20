namespace MockInterview.Api.Data;

public enum QuestionType
{
    Technical,
    Behavioral,
    Resume,
}

public class Question
{
    public Guid Id { get; set; }
    public Guid InterviewId { get; set; }

    /// <summary>The position in the interview, from 1. Later questions move back when a follow-up is inserted.</summary>
    public int Order { get; set; }

    /// <summary>The topic this question belongs to, from 0. A follow-up has the topic of its parent.</summary>
    public int TopicIndex { get; set; }

    public bool IsFollowUp { get; set; }

    // The question a follow-up belongs to; null for main questions.
    public Guid? ParentQuestionId { get; set; }

    public required string Text { get; set; }
    public QuestionType Type { get; set; }

    // Server-side only: never send these to the client before the interview is completed.
    public required string KeyAnswer { get; set; }
    public required string Rubric { get; set; }

    // Null until the question was shown to the user.
    public Answer? Answer { get; set; }
}
