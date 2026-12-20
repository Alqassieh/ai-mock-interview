using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace MockInterview.Api.Auth;

/// <summary>
/// Hashes passwords, and also emailed and backup codes: those are short enough that a fast hash could be reversed
/// by trying every code.
/// </summary>
public static class SecretHasher
{
    // OWASP's recommended Argon2id parameters.
    private const int MemoryKiB = 19 * 1024;
    private const int Iterations = 2;
    private const int Parallelism = 1;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    // The parameters are stored with each hash, so if they ever change, old hashes can be recognized.
    private static readonly string Prefix = $"$argon2id$v=19$m={MemoryKiB},t={Iterations},p={Parallelism}$";

    private static readonly Lazy<Task<string>> DummyHash = new(() => HashAsync("dummy"));

    public static async Task<string> HashAsync(string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return $"{Prefix}{Convert.ToBase64String(salt)}${Convert.ToBase64String(await ComputeAsync(secret, salt))}";
    }

    public static async Task<bool> VerifyAsync(string secret, string hash)
    {
        if (!hash.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The stored hash uses an unknown format or other parameters.");
        }

        var parts = hash[Prefix.Length..].Split('$');
        var actual = await ComputeAsync(secret, Convert.FromBase64String(parts[0]));
        return CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(parts[1]));
    }

    /// <summary>Takes as long as a real check, so the response time doesn't reveal whether an account exists.</summary>
    public static async Task VerifyDummyAsync(string secret) => await VerifyAsync(secret, await DummyHash.Value);

    private static async Task<byte[]> ComputeAsync(string secret, byte[] salt)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(secret))
        {
            Salt = salt,
            MemorySize = MemoryKiB,
            Iterations = Iterations,
            DegreeOfParallelism = Parallelism,
        };
        return await argon2.GetBytesAsync(HashBytes);
    }
}
