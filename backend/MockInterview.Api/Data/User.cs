namespace MockInterview.Api.Data;

public class User
{
    public Guid Id { get; set; }

    // Google's stable account identifier (the token's "sub" claim). Emails can change, this doesn't.
    public required string GoogleSubjectId { get; set; }

    public required string Email { get; set; }
    public required string Name { get; set; }
    public string? PictureUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime LastLoginAt { get; set; }
}
