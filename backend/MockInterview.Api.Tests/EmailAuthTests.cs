using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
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
        await WithDb(db => db.PendingSignIns.Where(p => p.Email.EndsWith(_domain)).ExecuteDeleteAsync());
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Signing_up_needs_the_emailed_code()
    {
        var client = CreateClient();
        var register = await Register(client, $"  Olivia@{_domain.ToUpperInvariant()} ");
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.Equal(new CodeChallenge(true, "verifyEmail", $"o***@{_domain}"),
            await register.Content.ReadFromJsonAsync<CodeChallenge>());
        AssertSecureCookie(register, "pending");

        // Nothing exists yet.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.False(await WithDb(db => db.Users.AnyAsync(u => u.Email == Email)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(CreateClient())).StatusCode);

        var code = _emails.LastCode(Email);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(client, WrongCode(code))).StatusCode);
        var verify = await Verify(client, code, rememberDevice: true);
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.DoesNotContain(verify.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("device=")); // login only
        var user = (await verify.Content.ReadFromJsonAsync<UserResponse>())!;
        Assert.Equal(new UserResponse(user.Id, Email, "Olivia", null, HasPassword: true, HasGoogle: false), user);
        Assert.Equal(user, await client.GetFromJsonAsync<UserResponse>("/api/auth/me"));

        // The pending cookie was cleared.
        Assert.Equal(HttpStatusCode.Gone, (await Verify(client, code)).StatusCode);
    }

    [Fact]
    public async Task Me_returns_exactly_the_agreed_fields()
    {
        var me = await (await SignUp()).GetFromJsonAsync<Dictionary<string, object?>>("/api/auth/me");

        Assert.Equal(["id", "email", "name", "pictureUrl", "hasPassword", "hasGoogle"], me!.Keys);
    }

    [Fact]
    public async Task Signing_up_with_a_registered_email_looks_the_same_but_never_works()
    {
        await SignUp();
        var newEmail = $"other@{_domain}"; // same first letter, so the masked emails match
        var (known, unknown) = (CreateClient(), CreateClient());

        var knownResponse = await Register(known, Email.ToUpperInvariant());
        var unknownResponse = await Register(unknown, newEmail);
        Assert.Equal(unknownResponse.StatusCode, knownResponse.StatusCode);
        Assert.Equal(await Body(unknownResponse), await Body(knownResponse));
        Assert.Equal(CookieShape(unknownResponse), CookieShape(knownResponse));

        // The owner is told, without a code.
        Assert.Contains("Someone tried to sign up", _emails.Last(Email));
        Assert.Equal("", _emails.LastCode(Email));

        // The second step doesn't give it away either.
        var wrong = WrongCode(_emails.LastCode(newEmail));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(unknown, wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(known, wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Resend(unknown)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Resend(known)).StatusCode);
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.NoContent, (await Resend(unknown)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Resend(known)).StatusCode);
        Assert.Equal("", _emails.LastCode(Email));

        static string CookieShape(HttpResponseMessage response) => Regex.Replace(
            Assert.Single(response.Headers.GetValues("Set-Cookie")), "=[^;]+|expires=[^;]+", "");
    }

    [Fact]
    public async Task Someone_else_signing_up_with_the_email_cannot_set_the_password()
    {
        var (owner, attacker) = (CreateClient(), CreateClient());
        await Register(owner);
        var ownersCode = _emails.LastCode(Email);
        await Register(attacker, password: "attacker password");
        var attackersCode = _emails.LastCode(Email); // also sent to the owner

        if (ownersCode != attackersCode) // one in a million
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(owner, attackersCode)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await Verify(owner, ownersCode)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Verify(attacker, attackersCode)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(CreateClient())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Login(CreateClient(), password: "attacker password")).StatusCode);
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
        await SignUp();
        var client = CreateClient();

        var wrongPassword = await Login(client, password: "wrong password");
        var unknownEmail = await Login(client, email: $"nobody@{_domain}");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(await Detail(wrongPassword), await Detail(unknownEmail));
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Every_login_needs_the_emailed_code()
    {
        await SignUp();
        var client = CreateClient();
        for (var i = 0; i < 2; i++)
        {
            var login = await Login(client);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            Assert.Equal(new CodeChallenge(true, "login", $"o***@{_domain}"),
                await login.Content.ReadFromJsonAsync<CodeChallenge>());
            AssertSecureCookie(login, "pending");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

            var verify = await Verify(client, _emails.LastCode(Email));
            Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
            Assert.DoesNotContain(verify.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("device="));
            Assert.Equal(await verify.Content.ReadFromJsonAsync<UserResponse>(),
                await client.GetFromJsonAsync<UserResponse>("/api/auth/me"));
            await client.PostAsync("/api/auth/logout", null);
        }
    }

    [Fact]
    public async Task A_remembered_device_skips_the_code_until_it_expires()
    {
        await SignUp();
        var client = CreateClient();
        AssertSecureCookie(await RememberDevice(client), "device");
        await client.PostAsync("/api/auth/logout", null);

        var sent = _emails.Count;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(client, password: "wrong password")).StatusCode);
        var login = await Login(client);
        Assert.Equal(Email, (await login.Content.ReadFromJsonAsync<UserResponse>())!.Email);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(sent, _emails.Count);

        // Only this browser is remembered, and only for this user.
        await AssertNeedsCode(CreateClient());
        var otherEmail = $"paul@{_domain}";
        await SignUp(otherEmail);
        await AssertNeedsCode(client, otherEmail);

        // The server checks the 30 days itself.
        var now = DateTime.UtcNow;
        var expiresAt = await WithDb(db => db.RememberedDevices
            .Where(d => db.Users.Any(u => u.Id == d.UserId && u.Email == Email)).Select(d => d.ExpiresAt).SingleAsync());
        Assert.InRange(expiresAt, now.AddDays(29.9), now.AddDays(30.1));
        await WithDb(db => db.RememberedDevices
            .Where(d => db.Users.Any(u => u.Id == d.UserId && u.Email == Email))
            .ExecuteUpdateAsync(set => set.SetProperty(d => d.ExpiresAt, now.AddMinutes(-1))));
        await AssertNeedsCode(client);
    }

    [Fact]
    public async Task Forgetting_devices_makes_all_of_them_need_a_code_again()
    {
        var signedIn = await SignUp();
        var (first, second) = (CreateClient(), CreateClient());
        await RememberDevice(first);
        await RememberDevice(second);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await CreateClient().PostAsync("/api/auth/devices/forget", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await signedIn.PostAsync("/api/auth/devices/forget", null)).StatusCode);

        await AssertNeedsCode(first);
        await AssertNeedsCode(second);
    }

    [Fact]
    public async Task Code_works_once()
    {
        await SignUp();
        var client = CreateClient(handleCookies: false);
        client.DefaultRequestHeaders.Add("Cookie", PendingCookie(await Login(client)));
        var code = _emails.LastCode(Email);

        Assert.Equal(HttpStatusCode.OK, (await Verify(client, code)).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Verify(client, code)).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_tries_kill_the_code()
    {
        await SignUp();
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
        var client = CreateClient(handleCookies: false);
        Assert.Equal(HttpStatusCode.Gone, (await Verify(client, "123456")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Resend(client)).StatusCode);

        // Send the cookie by hand: the server must reject it even if the browser hasn't dropped it.
        client.DefaultRequestHeaders.Add("Cookie", PendingCookie(await Register(client)));
        var code = _emails.LastCode(Email);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(client, WrongCode(code))).StatusCode);

        _time.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.Gone, (await Verify(client, code)).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Resend(client)).StatusCode);
        Assert.False(await WithDb(db => db.Users.AnyAsync(u => u.Email == Email)));
    }

    [Fact]
    public async Task Resend_has_a_cooldown_replaces_the_code_and_restarts_the_10_minutes()
    {
        var client = CreateClient();
        await Register(client);
        var oldCode = _emails.LastCode(Email);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Resend(client)).StatusCode);
        _time.Advance(TimeSpan.FromMinutes(9));
        Assert.Equal(HttpStatusCode.NoContent, (await Resend(client)).StatusCode);
        _time.Advance(TimeSpan.FromMinutes(9));

        var newCode = _emails.LastCode(Email);
        if (newCode != oldCode) // one in a million
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Verify(client, oldCode)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await Verify(client, newCode)).StatusCode);
    }

    [Theory]
    [InlineData("register")]
    [InlineData("login")]
    [InlineData("code/verify")]
    [InlineData("code/resend")]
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
        var signUp = await WithDb(db => db.PendingSignIns.AsNoTracking().SingleAsync(p => p.Email == Email));
        bodies.Add(await Body(await Verify(client, _emails.LastCode(Email))));
        bodies.Add(await Body(await client.GetAsync("/api/auth/me")));
        bodies.Add(await Body(await Login(client)));
        var login = await WithDb(db => db.PendingSignIns.AsNoTracking().SingleAsync(p => p.Email == Email));
        var verify = await Verify(client, _emails.LastCode(Email), rememberDevice: true);
        bodies.Add(await Body(verify));

        var user = await WithDb(db => db.Users.AsNoTracking().SingleAsync(u => u.Email == Email));
        Assert.All([signUp.PasswordHash!, signUp.CodeHash!, login.CodeHash!, user.PasswordHash!],
            hash => Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", hash));
        Assert.True(await SecretHasher.VerifyAsync(Password, user.PasswordHash!));
        Assert.NotEqual(user.PasswordHash, await SecretHasher.HashAsync(Password)); // random salt

        var token = verify.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("device="))["device=".Length..].Split(';')[0];
        var tokenHash = await WithDb(db => db.RememberedDevices.Where(d => d.UserId == user.Id)
            .Select(d => d.TokenHash).SingleAsync());
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), tokenHash);

        Assert.All(bodies, body =>
        {
            Assert.DoesNotContain("argon2", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(token, body);
        });
    }

    [Fact]
    public async Task Google_needs_no_code_but_a_verified_email()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await GoogleLogin(CreateClient(), verified: false)).StatusCode);
        Assert.False(await WithDb(db => db.Users.AnyAsync(u => u.Email == Email)));

        var user = await (await SignUp()).GetFromJsonAsync<UserResponse>("/api/auth/me");
        var unverified = CreateClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await GoogleLogin(unverified, verified: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await unverified.GetAsync("/api/auth/me")).StatusCode);

        var linked = await GoogleLogin(CreateClient(), verified: true);
        Assert.Equal(user! with { HasGoogle = true }, await linked.Content.ReadFromJsonAsync<UserResponse>());
    }

    [Fact]
    public async Task A_failed_email_returns_503_and_can_be_retried_at_once()
    {
        var client = CreateClient();
        _emails.Fail = true;
        var register = await Register(client);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, register.StatusCode);
        Assert.False(register.Headers.Contains("Set-Cookie"));

        _emails.Fail = false;
        await Register(client);
        _time.Advance(TimeSpan.FromSeconds(61));
        _emails.Fail = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Resend(client)).StatusCode);
        _emails.Fail = false;
        Assert.Equal(HttpStatusCode.NoContent, (await Resend(client)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Verify(client, _emails.LastCode(Email))).StatusCode);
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

    /// <summary>Creates the account and returns a signed-in client.</summary>
    private async Task<HttpClient> SignUp(string? email = null)
    {
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await Register(client, email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Verify(client, _emails.LastCode(email ?? Email))).StatusCode);
        return client;
    }

    private async Task<HttpResponseMessage> RememberDevice(HttpClient client)
    {
        await AssertNeedsCode(client);
        var verify = await Verify(client, _emails.LastCode(Email), rememberDevice: true);
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        return verify;
    }

    private async Task AssertNeedsCode(HttpClient client, string? email = null)
    {
        var login = await Login(client, email);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True((await login.Content.ReadFromJsonAsync<CodeChallenge>())!.CodeRequired);
    }

    private static void AssertSecureCookie(HttpResponseMessage response, string name)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith($"{name}=")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
    }

    private static string PendingCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("pending=")).Split(';')[0];

    private Task<HttpResponseMessage> Register(
        HttpClient client, string? email = null, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Olivia", email ?? Email, password));

    private Task<HttpResponseMessage> Login(HttpClient client, string? email = null, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email ?? Email, password));

    private Task<HttpResponseMessage> GoogleLogin(HttpClient client, bool verified)
    {
        var subject = $"test-{Guid.NewGuid()}";
        _google.WithEmail(subject, Email, verified);
        return client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest(subject));
    }

    private static Task<HttpResponseMessage> Verify(HttpClient client, string code, bool rememberDevice = false) =>
        client.PostAsJsonAsync("/api/auth/code/verify", new VerifyCodeRequest(code, rememberDevice));

    private static Task<HttpResponseMessage> Resend(HttpClient client) =>
        client.PostAsync("/api/auth/code/resend", null);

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

        public int Count => _sent.Count;

        public string Last(string to) => _sent.Last(email => email.To == to).Html;

        /// <summary>Empty if the last email has no code.</summary>
        public string LastCode(string to) => Regex.Match(Last(to), @">(\d{6})<").Groups[1].Value;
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
