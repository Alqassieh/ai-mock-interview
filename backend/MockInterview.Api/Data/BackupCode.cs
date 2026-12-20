namespace MockInterview.Api.Data;

/// <summary>An unused backup code. Using it deletes it.</summary>
public class BackupCode
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required string CodeHash { get; set; }
}
