namespace MockInterview.Api.Data;

public enum EmailCodePurpose
{
    Login,
    EnableTwoFactor,
}

/// <summary>The latest code emailed to a user. There is at most one per purpose; a new code replaces the old one.</summary>
public class EmailCode
{
    public Guid UserId { get; set; }
    public EmailCodePurpose Purpose { get; set; }
    public required string CodeHash { get; set; }
    public int Attempts { get; set; }
    public DateTime SentAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
