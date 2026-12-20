namespace MockInterview.Api.Data;

/// <summary>What job matching needs to know about a resume. Computed once, without AI.</summary>
public class ResumeProfile
{
    public Guid ResumeId { get; set; }
    public string[] Skills { get; set; } = [];

    /// <summary>Full years of work experience, going by the dates in the resume.</summary>
    public int EstimatedYears { get; set; }
}
