namespace MockInterview.Api.Data;

/// <summary>A browser that can log in to the user's account with only the password.</summary>
public class RememberedDevice
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required byte[] TokenHash { get; set; }
    public DateTime ExpiresAt { get; set; }
}
