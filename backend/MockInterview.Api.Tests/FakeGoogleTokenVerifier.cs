using Google.Apis.Auth;
using MockInterview.Api.Auth;

namespace MockInterview.Api.Tests;

/// <summary>
/// Accepts any token and uses it as the Google subject ID, so tests can sign in as any user. The email is the one
/// set with <see cref="WithEmail"/>, or a verified one that is unique to the subject.
/// </summary>
public class FakeGoogleTokenVerifier : IGoogleTokenVerifier
{
    private readonly Dictionary<string, (string Email, bool Verified)> _emails = [];

    public void WithEmail(string subject, string email, bool verified) => _emails[subject] = (email, verified);

    public Task<GoogleJsonWebSignature.Payload?> VerifyAsync(string idToken)
    {
        var (email, verified) = _emails.GetValueOrDefault(idToken, ($"{idToken}@example.com", true));
        return Task.FromResult<GoogleJsonWebSignature.Payload?>(
            new() { Subject = idToken, Email = email, EmailVerified = verified, Name = "Test User" });
    }
}
