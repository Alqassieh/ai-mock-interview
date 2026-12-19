namespace MockInterview.Api.Data;

/// <summary>Created when its question is first shown, filled in when the user submits.</summary>
public class Answer
{
    public Guid Id { get; set; }
    public Guid QuestionId { get; set; }
    public Question Question { get; set; } = null!;

    public string Text { get; set; } = "";
    public DateTime ServedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public bool TimedOut { get; set; }

    // Set by the evaluation. Server-side only until the interview is completed.
    public int? Score { get; set; }
    public string? Feedback { get; set; }
    public string[] Strengths { get; set; } = [];
    public string[] Missing { get; set; } = [];
}
