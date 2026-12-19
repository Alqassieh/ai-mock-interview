using System.Net;
using System.Net.Http.Json;
using Google.Apis.Auth;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;

namespace MockInterview.Api.Tests;

public class AuthEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Me_returns_401_without_a_session()
    {
        var response = await factory.CreateClient().GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("not.a.token")]
    [InlineData("e30.e30.e30")] // three valid base64 parts containing empty JSON objects
    public async Task Invalid_google_token_is_rejected_with_401(string? idToken)
    {
        var response = await factory.CreateClient()
            .PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest(idToken));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Valid_login_creates_one_user_and_a_session_that_logout_ends()
    {
        var subject = $"test-{Guid.NewGuid()}";
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IGoogleTokenVerifier>(new FakeVerifier(subject))));
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .AsNoTracking().Where(u => u.GoogleSubjectId == subject);
        var client = app.CreateClient(factory.ClientOptions);

        try
        {
            var login = await client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("valid"));
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
            Assert.Contains("httponly", cookie);
            Assert.Contains("secure", cookie);
            Assert.Contains("samesite=strict", cookie);
            var first = await users.SingleAsync();

            var me = await client.GetFromJsonAsync<UserResponse>("/api/auth/me");
            Assert.Equal(new UserResponse(first.Id, "test@example.com", "Test User", null), me);

            await client.PostAsJsonAsync("/api/auth/google", new GoogleLoginRequest("valid"));
            var second = await users.SingleAsync();
            Assert.Equal(first.CreatedAt, second.CreatedAt);
            Assert.True(second.LastLoginAt > first.LastLoginAt);

            var logout = await client.PostAsync("/api/auth/logout", null);
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        }
        finally
        {
            await users.ExecuteDeleteAsync();
        }
    }

    private class FakeVerifier(string subject) : IGoogleTokenVerifier
    {
        public Task<GoogleJsonWebSignature.Payload?> VerifyAsync(string idToken) =>
            Task.FromResult<GoogleJsonWebSignature.Payload?>(
                new() { Subject = subject, Email = "test@example.com", Name = "Test User" });
    }
}
