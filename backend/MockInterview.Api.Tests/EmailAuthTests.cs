using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;
using MockInterview.Api.Email;

namespace MockInterview.Api.Tests;

public sealed class EmailAuthTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Password = "correct horse";

    // Unique to this run, and lowercase like the API stores it.
    private readonly string _domain = $"test-{Guid.NewGuid():N}.example.com";
    private readonly WebApplicationFactory<Program> _app;
    private readonly Uri _baseAddress;
    private readonly FakeEmailSender _emails = new();
    private readonly FakeGoogleTokenVerifier _google = new();
    private readonly FakeTime _time = new();

    public EmailAuthTests(ApiFactory factory)
    {
        _baseAddress = factory.ClientOptions.BaseAddress;
        _app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEmailSender>(_emails);
            services.AddSingleton<IGoogleTokenVerifier>(_google);
            services.AddSingleton<TimeProvider>(_time);
            services.AddSingleton<IStartupFilter, ClientIpFilter>();
        }));
    }

    private string Email => $"olivia@{_domain}";

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await WithDb(db => db.Users.Where(u => u.Email.EndsWith(_domain)).ExecuteDeleteAsync());
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Register_then_login()
    {
        var client = CreateClient();
        var register = await Register(client, $"  Olivia@{_domain.ToUpperInvariant()} ");
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        var user = (await register.Content.ReadFromJsonAsync<UserResponse>())!;
        Assert.Equal(new UserResponse(user.Id, Email, "Olivia", null,
            HasPassword: true, HasGoogle: false, TwoFactorEnabled: false), user);
        Assert.Equal(user, await client.GetFromJsonAsync<UserResponse>("/api/auth/me"));

        var otherClient = CreateClient();
        var login = await Login(otherClient);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(user, await otherClient.GetFromJsonAsync<UserResponse>("/api/auth/me"));
    }

    [Theory]
    [InlineData("", "a@example.com", Password)]
    [InlineData("Olivia", "not-an-email", Password)]
    [InlineData("Olivia", "Olivia <a@example.com>", Password)]
    [InlineData("Olivia", "a@example.com", "1234567")]
    [InlineData(null, null, null)]
    public async Task Invalid_registration_returns_400(string? name, string? email, string? password)
    {
        var response = await CreateClient().PostAsJsonAsync(
            "/api/auth/register", new RegisterRequest(name, email, password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Length_limits_are_enforced()
    {
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Olivia", Email, new string('x', 129)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(new string('x', 101), Email, Password))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(new string('x', 100), Email, new string('x', 128)))).StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_return_the_same_401()
    {
        await Register(CreateClient());
        var client = CreateClient();

        var wrongPassword = await Login(client, password: "wrong password");
        var unknownEmail = await Login(client, email: $"nobody@{_domain}");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(await Detail(wrongPassword), await Detail(unknownEmail));
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Duplicate_email_returns_409()
    {
        await Register(CreateClient());

        var response = await Register(CreateClient(), Email.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("An account with this email already exists. Log in instead.", await Detail(response));
    }

    [Fact]
    public async Task Two_factor_login_needs_the_emailed_code()
    {
        await RegisterWithTwoFactor();
        var client = CreateClient();

        var login = await Login(client);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(new TwoFactorChallenge(true, $"o***@{_domain}"),
            await login.Content.ReadFromJsonAsync<TwoFactorChallenge>());
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.StartsWith("2fa_pending=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

        var code = _emails.LastCode(Email);
        var verify = await Verify(client, code);
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.True((await verify.Content.ReadFromJsonAsync<UserResponse>())!.TwoFactorEnabled);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        // The pending cookie was cleared.
        Assert.Equal(HttpStatusCode.Gone, (await Verify(client, code)).StatusCode);
    }

    [Fact]
    public async Task Emailed_code_works_once()
    {
        await RegisterWithTwoFactor();
        var (first, second) = (CreateClient(), CreateClient());
        await Login(first);
        await Login(second);
        var code = _emails.LastCode(Email);

        Assert.Equal(HttpStatusCode.OK, (await Verify(first, code)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(second, code)).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_tries_kill_the_code()
    {
        await RegisterWithTwoFactor();
        var client = CreateClient();
        await Login(client);
        var code = _emails.LastCode(Email);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(client, WrongCode(code))).StatusCode);
        }

        UseNewIp(client); // past the rate limit, which would also stop this attempt
        Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(client, code)).StatusCode);

        // A new code works again.
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.NoContent, (await Resend(client)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Verify(client, _emails.LastCode(Email))).StatusCode);
    }

    [Fact]
    public async Task Expired_or_missing_pending_sign_in_returns_410()
    {
        await RegisterWithTwoFactor();
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.Gone, (await Verify(client, "123456")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Resend(client)).StatusCode);

        // Send the cookie by hand: the server must reject it even if the browser hasn't dropped it.
        var login = await Login(client);
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        var replay = CreateClient(handleCookies: false);
        replay.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Verify(replay, WrongCode(_emails.LastCode(Email)))).StatusCode);

        _time.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.Gone, (await Verify(replay, _emails.LastCode(Email))).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Resend(replay)).StatusCode);
    }

    [Fact]
    public async Task Resend_has_a_cooldown_and_replaces_the_code()
    {
        await RegisterWithTwoFactor();
        var client = CreateClient();
        await Login(client);
        var oldCode = _emails.LastCode(Email);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Resend(client)).StatusCode);
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.NoContent, (await Resend(client)).StatusCode);

        var newCode = _emails.LastCode(Email);
        if (newCode != oldCode) // one in a million
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(client, oldCode)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await Verify(client, newCode)).StatusCode);
    }

    [Fact]
    public async Task Enabling_code_expires_after_10_minutes()
    {
        var client = CreateClient();
        await Register(client);
        await client.PostAsync("/api/auth/2fa/email/start", null);
        _time.Advance(TimeSpan.FromMinutes(11));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Confirm(client, _emails.LastCode(Email))).StatusCode);
    }

    [Fact]
    public async Task Backup_code_works_once()
    {
        var (_, codes) = await RegisterWithTwoFactor();
        Assert.Equal(10, codes.Distinct().Count());
        Assert.All(codes, code => Assert.Matches("^[a-z0-9]{4}-[a-z0-9]{4}$", code));

        var client = CreateClient();
        await Login(client);
        Assert.Equal(HttpStatusCode.OK, (await VerifyBackup(client, codes[3].ToUpperInvariant())).StatusCode);

        await Login(client);
        Assert.Equal(HttpStatusCode.Unauthorized, (await VerifyBackup(client, codes[3])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await VerifyBackup(client, codes[4])).StatusCode);
    }

    [Fact]
    public async Task Disabling_needs_the_password_and_clears_backup_codes()
    {
        var (client, _) = await RegisterWithTwoFactor();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Disable(client, "wrong password")).StatusCode);
        Assert.True((await client.GetFromJsonAsync<UserResponse>("/api/auth/me"))!.TwoFactorEnabled);

        Assert.Equal(HttpStatusCode.NoContent, (await Disable(client, Password)).StatusCode);
        var user = (await client.GetFromJsonAsync<UserResponse>("/api/auth/me"))!;
        Assert.False(user.TwoFactorEnabled);
        Assert.Equal(0, await WithDb(db => db.BackupCodes.CountAsync(c => c.UserId == user.Id)));
        Assert.Equal(user, await (await Login(CreateClient())).Content.ReadFromJsonAsync<UserResponse>());
    }

    [Fact]
    public async Task Two_factor_settings_need_a_session_and_a_password()
    {
        var anonymous = CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsync("/api/auth/2fa/email/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Confirm(anonymous, "123456")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Disable(anonymous, Password)).StatusCode);

        var googleOnly = CreateClient();
        await GoogleLogin(googleOnly, verified: true);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await googleOnly.PostAsync("/api/auth/2fa/email/start", null)).StatusCode);
    }

    [Theory]
    [InlineData("register")]
    [InlineData("login")]
    [InlineData("2fa/verify")]
    public async Task Sixth_request_in_a_minute_returns_429(string endpoint)
    {
        var client = CreateClient();
        for (var i = 0; i < 5; i++)
        {
            var allowed = await client.PostAsJsonAsync($"/api/auth/{endpoint}", new { });
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        var limited = await client.PostAsJsonAsync($"/api/auth/{endpoint}", new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(await Detail(limited));

        UseNewIp(client);
        var otherIp = await client.PostAsJsonAsync($"/api/auth/{endpoint}", new { });
        Assert.NotEqual(HttpStatusCode.TooManyRequests, otherIp.StatusCode);
    }

    [Fact]
    public async Task Secrets_are_stored_hashed_and_never_returned()
    {
        var client = CreateClient();
        var bodies = new List<string> { await Body(await Register(client)) };
        await client.PostAsync("/api/auth/2fa/email/start", null);
        var confirm = await Confirm(client, _emails.LastCode(Email));
        bodies.Add(await Body(confirm));
        var codes = (await confirm.Content.ReadFromJsonAsync<BackupCodesResponse>())!.BackupCodes;
        bodies.Add(await Body(await client.GetAsync("/api/auth/me")));
        bodies.Add(await Body(await Login(client)));
        var code = _emails.LastCode(Email);

        var user = await WithDb(db => db.Users.AsNoTracking().SingleAsync(u => u.Email == Email));
        var emailCode = await WithDb(db => db.EmailCodes.AsNoTracking().SingleAsync(c => c.UserId == user.Id));
        var backupHashes = await WithDb(db =>
            db.BackupCodes.Where(c => c.UserId == user.Id).Select(c => c.CodeHash).ToListAsync());
        bodies.Add(await Body(await Verify(client, code)));

        Assert.Equal(10, backupHashes.Count);
        Assert.All([user.PasswordHash!, emailCode.CodeHash, .. backupHashes],
            hash => Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", hash));
        Assert.True(await SecretHasher.VerifyAsync(Password, user.PasswordHash!));
        Assert.NotEqual(user.PasswordHash, await SecretHasher.HashAsync(Password)); // random salt
        Assert.All(bodies, body =>
        {
            Assert.DoesNotContain("argon2", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
        });
        Assert.DoesNotContain(codes, c => backupHashes.Any(h => h.Contains(c)));
    }

    [Fact]
    public async Task Google_links_to_an_existing_account_only_with_a_verified_email()
    {
        var user = await (await Register(CreateClient())).Content.ReadFromJsonAsync<UserResponse>();

        var unverified = CreateClient();
        Assert.Equal(HttpStatusCode.Conflict, (await GoogleLogin(unverified, verified: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await unverified.GetAsync("/api/auth/me")).StatusCode);

        var linked = await GoogleLogin(CreateClient(), verified: true);
        Assert.Equal(user! with { HasGoogle = true }, await linked.Content.ReadFromJsonAsync<UserResponse>());
    }

    [Fact]
    public async Task Failed_email_returns_503_without_a_pending_sign_in()
    {
        await RegisterWithTwoFactor();
        var client = CreateClient();
        _emails.Fail = true;
        var login = await Login(client);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, login.StatusCode);
        Assert.False(login.Headers.Contains("Set-Cookie"));
    }

    private HttpClient CreateClient(bool handleCookies = true)
    {
        var client = _app.CreateClient(new() { BaseAddress = _baseAddress, HandleCookies = handleCookies });
        UseNewIp(client);
        return client;
    }

    /// <summary>The rate limit is per IP address, so give clients their own.</summary>
    private static void UseNewIp(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove(ClientIpFilter.Header);
        client.DefaultRequestHeaders.Add(
            ClientIpFilter.Header, new IPAddress(Guid.NewGuid().ToByteArray()).ToString());
    }

    private async Task<(HttpClient Client, string[] BackupCodes)> RegisterWithTwoFactor()
    {
        var client = CreateClient();
        (await Register(client)).EnsureSuccessStatusCode();
        var start = await client.PostAsync("/api/auth/2fa/email/start", null);
        Assert.Equal(HttpStatusCode.NoContent, start.StatusCode);
        var code = _emails.LastCode(Email);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Confirm(client, WrongCode(code))).StatusCode);
        var confirm = await Confirm(client, code);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        return (client, (await confirm.Content.ReadFromJsonAsync<BackupCodesResponse>())!.BackupCodes);
    }

    private Task<HttpResponseMessage> Register(HttpClient client, string? email = null) =>
        client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Olivia", email ?? Email, Password));

    private Task<HttpResponseMessage> Login(HttpClient client, string? email = null, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email ?? Email, password));

    private Task<HttpResponseMessage> GoogleLogin(HttpClient client, bool verified)
    {
        var subject = $"test-{Guid.NewGuid()}";
        _google.WithEmail(subject, Email, verified);
        return client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest(subject));
    }

    private static Task<HttpResponseMessage> Verify(HttpClient client, string code) =>
        client.PostAsJsonAsync("/api/auth/2fa/verify", new { code });

    private static Task<HttpResponseMessage> VerifyBackup(HttpClient client, string backupCode) =>
        client.PostAsJsonAsync("/api/auth/2fa/verify", new { backupCode });

    private static Task<HttpResponseMessage> Resend(HttpClient client) =>
        client.PostAsync("/api/auth/2fa/resend", null);

    private static Task<HttpResponseMessage> Confirm(HttpClient client, string code) =>
        client.PostAsJsonAsync("/api/auth/2fa/email/confirm", new { code });

    private static Task<HttpResponseMessage> Disable(HttpClient client, string password) =>
        client.PostAsJsonAsync("/api/auth/2fa/disable", new { password });

    private static string WrongCode(string code) => code == "000000" ? "000001" : "000000";

    private static Task<string> Body(HttpResponseMessage response) => response.Content.ReadAsStringAsync();

    private static async Task<string?> Detail(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Dictionary<string, object>>())!["detail"].ToString();

    private async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = _app.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private sealed class FakeEmailSender : IEmailSender
    {
        private readonly List<(string To, string Html)> _sent = [];

        public bool Fail { get; set; }

        public Task SendAsync(string to, string subject, string html, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new IOException("The mail server is down.");
            }

            _sent.Add((to, html));
            return Task.CompletedTask;
        }

        public string LastCode(string to) =>
            Regex.Match(_sent.Last(email => email.To == to).Html, @">(\d{6})<").Groups[1].Value;
    }

    private sealed class FakeTime : TimeProvider
    {
        private TimeSpan _offset;

        public void Advance(TimeSpan by) => _offset += by;

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _offset;
    }

    /// <summary>The test server has no client IP address, so take it from a header.</summary>
    private sealed class ClientIpFilter : IStartupFilter
    {
        public const string Header = "X-Test-IP";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[Header].ToString());
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
