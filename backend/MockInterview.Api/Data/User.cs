namespace MockInterview.Api.Data;

public class User
{
    public Guid Id { get; set; }

    // Google's stable account identifier (the token's "sub" claim). Emails can change, this doesn't.
    // Null until the user signs in with Google.
    public string? GoogleSubjectId { get; set; }

    /// <summary>Verified, lowercase and unique.</summary>
    public required string Email { get; set; }

    // Null for users who only sign in with Google. Changing it must also forget the user's remembered devices.
    public string? PasswordHash { get; set; }
    public required string Name { get; set; }
    public string? PictureUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime LastLoginAt { get; set; }
}
