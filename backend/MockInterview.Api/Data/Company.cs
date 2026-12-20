namespace MockInterview.Api.Data;

/// <summary>The applicant tracking systems whose public job boards can be read.</summary>
public enum Ats
{
    Greenhouse,
    Lever,
    Ashby,
}

public class Company
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public Ats Ats { get; set; }

    /// <summary>The company's name in the job board's URLs.</summary>
    public required string Slug { get; set; }

    // Null for companies that were added by importing a link.
    public string? Domain { get; set; }
}
