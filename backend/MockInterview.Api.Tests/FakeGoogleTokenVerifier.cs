using Google.Apis.Auth;
using MockInterview.Api.Auth;

namespace MockInterview.Api.Tests;

/// <summary>Accepts any token and uses it as the Google subject ID, so tests can sign in as any user.</summary>
public class FakeGoogleTokenVerifier : IGoogleTokenVerifier
{
    public Task<GoogleJsonWebSignature.Payload?> VerifyAsync(string idToken) =>
        Task.FromResult<GoogleJsonWebSignature.Payload?>(
            new() { Subject = idToken, Email = "test@example.com", Name = "Test User" });
}
