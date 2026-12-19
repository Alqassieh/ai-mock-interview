using Google.Apis.Auth;

namespace MockInterview.Api.Auth;

public interface IGoogleTokenVerifier
{
    /// <summary>Returns the token's payload, or null if the token is not valid for this app.</summary>
    Task<GoogleJsonWebSignature.Payload?> VerifyAsync(string idToken);
}

public class GoogleTokenVerifier(string clientId) : IGoogleTokenVerifier
{
    private readonly GoogleJsonWebSignature.ValidationSettings _settings = new() { Audience = [clientId] };

    public async Task<GoogleJsonWebSignature.Payload?> VerifyAsync(string idToken)
    {
        try
        {
            // Checks the signature, issuer, expiry and audience.
            return await GoogleJsonWebSignature.ValidateAsync(idToken, _settings);
        }
        // Malformed tokens can fail while being decoded, before the library's own validation.
        // Anything else (e.g. Google's certificates being unreachable) is a server error, not a bad token.
        catch (Exception e) when (e is InvalidJwtException or FormatException or ArgumentException
            or Newtonsoft.Json.JsonException)
        {
            return null;
        }
    }
}
