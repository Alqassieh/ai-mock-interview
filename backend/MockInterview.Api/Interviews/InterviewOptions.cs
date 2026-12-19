namespace MockInterview.Api.Interviews;

/// <summary>The "Interview" section in appsettings.json.</summary>
public class InterviewOptions
{
    public int SecondsPerQuestion { get; set; }

    /// <summary>Waiting times before trying again when the AI service is unavailable during an evaluation.</summary>
    public int[] EvaluationRetrySeconds { get; set; } = [];
}
