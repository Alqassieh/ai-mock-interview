namespace MockInterview.Api.Data;

/// <summary>How a resume fits a job, according to the AI. Generated once for each version of the posting.</summary>
public class JobFitReport
{
    public Guid ResumeId { get; set; }
    public required string JobFingerprint { get; set; }

    // A serialized FitReport.
    public required string ReportJson { get; set; }

    public DateTime CreatedAt { get; set; }
}
