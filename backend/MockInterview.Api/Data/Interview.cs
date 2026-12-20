namespace MockInterview.Api.Data;

public enum InterviewStatus
{
    /// <summary>The analysis and questions are being generated.</summary>
    Generating,

    /// <summary>Generating failed. There is nothing to show.</summary>
    Failed,

    /// <summary>The analysis and questions exist, no question was shown yet.</summary>
    Ready,

    InProgress,

    /// <summary>All questions are answered, the results are being prepared.</summary>
    Evaluating,

    /// <summary>Evaluating failed. The user can start it again.</summary>
    EvaluationFailed,

    Completed,
}

public class Interview
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    // Null once the resume is deleted. The interview stays, so deleting resumes doesn't reset the daily limit.
    public Guid? ResumeId { get; set; }

    public required string JobTitle { get; set; }

    // Null if the interview isn't for a posting, or if that was deleted.
    public Guid? JobId { get; set; }
    public Job? Job { get; set; }

    /// <summary>The posting's description or one the user pasted, as it was when the interview was created.</summary>
    public string? JobDescription { get; set; }

    public InterviewStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }

    // A serialized CvAnalysis; null while Generating and when Failed.
    public string? AnalysisJson { get; set; }

    // Set when Completed. SummaryJson is a serialized InterviewSummary.
    public int? OverallScore { get; set; }
    public string? SummaryJson { get; set; }

    public List<Question> Questions { get; set; } = [];
}
