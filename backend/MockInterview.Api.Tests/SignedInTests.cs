using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;
using MockInterview.Api.Llm;
using MockInterview.Api.Resumes;

namespace MockInterview.Api.Tests;

/// <summary>Lets tests sign in as any user, and deletes those users with all their data afterwards.</summary>
public abstract class SignedInTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    protected static readonly string[] ResumeLines =
    [
        "Jane Doe - Software Engineer",
        "Five years of experience building web applications in C# and TypeScript.",
        "Led the migration of a billing system to PostgreSQL.",
    ];

    private readonly string _subjectPrefix = $"test-{Guid.NewGuid()}";
    private readonly WebApplicationFactory<Program> _app;
    private readonly WebApplicationFactoryClientOptions _clientOptions;

    protected SignedInTests(ApiFactory factory)
    {
        _clientOptions = factory.ClientOptions;
        _app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IGoogleTokenVerifier, FakeGoogleTokenVerifier>();
            services.AddSingleton<ILlmClient>(Llm);
            services.AddHttpClient<JobBoardClient>().ConfigurePrimaryHttpMessageHandler(() => Boards);
        }));
    }

    protected FakeLlmClient Llm { get; } = new();

    protected FakeJobBoards Boards { get; } = new();

    protected IServiceProvider Services => _app.Services;

    public Task InitializeAsync() => Task.CompletedTask;

    public virtual async Task DisposeAsync()
    {
        await WithDb(db => db.Users
            .Where(user => user.GoogleSubjectId!.StartsWith(_subjectPrefix)).ExecuteDeleteAsync());
        await _app.DisposeAsync();
    }

    protected HttpClient CreateClient() => _app.CreateClient(_clientOptions);

    protected async Task<HttpClient> SignIn(string user)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/google", new GoogleLoginRequest($"{_subjectPrefix}-{user}"));
        response.EnsureSuccessStatusCode();
        return client;
    }

    protected static Task<HttpResponseMessage> Upload(HttpClient client, string fileName, byte[] content) =>
        client.PostAsync("/api/resumes",
            new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } });

    protected static async Task<Guid> UploadResume(HttpClient client)
    {
        var response = await Upload(client, "cv.docx", TestFiles.Docx(ResumeLines));
        return (await response.Content.ReadFromJsonAsync<ResumeSummary>())!.Id;
    }

    protected async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = _app.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
