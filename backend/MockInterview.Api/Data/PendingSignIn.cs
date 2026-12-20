namespace MockInterview.Api.Data;

public enum SignInPurpose
{
    /// <summary>Signing up: the account is created once the emailed code proves who owns the address.</summary>
    VerifyEmail,

    /// <summary>The password was right, and the emailed code is the second step.</summary>
    Login,
}

/// <summary>
/// A sign-up or login that waits for its emailed code. Every attempt has its own row, which only the browser that
/// started it can finish. So if someone else signs up with the same email, their password can't end up on the account.
/// </summary>
public class PendingSignIn
{
    public Guid Id { get; set; }
    public SignInPurpose Purpose { get; set; }
    public required string Email { get; set; }

    // Only for Login.
    public Guid? UserId { get; set; }

    // Only for VerifyEmail: what the account will be created with.
    public string? Name { get; set; }
    public string? PasswordHash { get; set; }

    // Null if the email already has an account. No code works then, but the client can't tell.
    public string? CodeHash { get; set; }

    public int Attempts { get; set; }
    public DateTime SentAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
