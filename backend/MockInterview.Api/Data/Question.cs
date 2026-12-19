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
    public int Order { get; set; }
    public required string Text { get; set; }
    public QuestionType Type { get; set; }

    // Server-side only: never send these to the client before the interview is completed.
    public required string KeyAnswer { get; set; }
    public required string Rubric { get; set; }

    // Null until the question was shown to the user.
    public Answer? Answer { get; set; }
}
