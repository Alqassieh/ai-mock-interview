namespace MockInterview.Api.Data;

public enum Sponsorship
{
    /// <summary>The description doesn't say.</summary>
    Unknown,

    /// <summary>The company sponsors visas for this job.</summary>
    Ok,

    /// <summary>The job needs a citizen, a clearance or someone who never needs a visa.</summary>
    Blocked,
}

/// <summary>A posting from a company's public job board.</summary>
public class Job
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    /// <summary>The job board's own ID.</summary>
    public required string ExternalId { get; set; }

    public Ats Ats { get; set; }
    public required string Title { get; set; }
    public required string Location { get; set; }
    public bool IsRemote { get; set; }
    public bool IsUsBased { get; set; }
    public required string Url { get; set; }
    public DateTime PostedAt { get; set; }

    // Written by the company, so untrusted.
    public required string DescriptionText { get; set; }

    /// <summary>SHA-256 of the title, description and location. Changes when the posting is edited.</summary>
    public required string Fingerprint { get; set; }

    public int? MinYears { get; set; }
    public string? Salary { get; set; }
    public Sponsorship Sponsorship { get; set; }
    public string[] Skills { get; set; } = [];
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
}

/// <summary>A finished scan of all job boards.</summary>
public class JobScan
{
    public Guid Id { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime FinishedAt { get; set; }
    public int CompaniesScanned { get; set; }
    public int CompaniesFailed { get; set; }
}
