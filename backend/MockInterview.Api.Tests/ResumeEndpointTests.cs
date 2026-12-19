using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;
using MockInterview.Api.Resumes;

namespace MockInterview.Api.Tests;

public class ResumeEndpointTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly string[] ResumeLines =
    [
        "Jane Doe - Software Engineer",
        "Five years of experience building web applications in C# and TypeScript.",
        "Led the migration of a billing system to PostgreSQL.",
    ];

    private readonly string _subjectPrefix = $"test-{Guid.NewGuid()}";
    private readonly WebApplicationFactory<Program> _app;
    private readonly WebApplicationFactoryClientOptions _clientOptions;

    public ResumeEndpointTests(ApiFactory factory)
    {
        _clientOptions = factory.ClientOptions;
        _app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IGoogleTokenVerifier, FakeGoogleTokenVerifier>()));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        using (var scope = _app.Services.CreateScope())
        {
            // Their resumes are deleted along with them.
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
                .Where(user => user.GoogleSubjectId.StartsWith(_subjectPrefix)).ExecuteDeleteAsync();
        }

        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Requires_a_session()
    {
        var client = _app.CreateClient(_clientOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/resumes")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Upload(client, "cv.pdf", TestFiles.Pdf(ResumeLines))).StatusCode);
    }

    [Theory]
    [InlineData("cv.pdf")]
    [InlineData("cv.docx")]
    public async Task Accepts_a_valid_file_and_extracts_its_text(string fileName)
    {
        var client = await SignIn("a");
        var content = fileName.EndsWith(".pdf") ? TestFiles.Pdf(ResumeLines) : TestFiles.Docx(ResumeLines);

        var response = await Upload(client, fileName, content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var resume = await client.GetFromJsonAsync<ResumeDetail>(response.Headers.Location);
        Assert.Equal(fileName, resume!.FileName);
        Assert.All(ResumeLines, line => Assert.Contains(line, resume.ExtractedText));
    }

    [Fact]
    public async Task Rejects_a_text_file_renamed_to_pdf()
    {
        var content = Encoding.UTF8.GetBytes(string.Join('\n', ResumeLines));

        await AssertRejected("cv.pdf", content, HttpStatusCode.BadRequest, "Only PDF and DOCX");
    }

    [Fact]
    public async Task Rejects_files_over_5_MB()
    {
        var content = new byte[5 * 1024 * 1024 + 1];
        "%PDF-1.7"u8.CopyTo(content);

        await AssertRejected("cv.pdf", content, HttpStatusCode.RequestEntityTooLarge, "larger than 5 MB");
    }

    [Fact]
    public Task Rejects_an_empty_file() =>
        AssertRejected("cv.pdf", [], HttpStatusCode.BadRequest, "empty");

    [Fact]
    public Task Rejects_a_pdf_without_enough_text() =>
        AssertRejected("scan.pdf", TestFiles.Pdf("Page 1"), HttpStatusCode.BadRequest, "Almost no text");

    [Theory]
    [InlineData("cv.pdf", "%PDF-1.7 but then nothing that makes sense")]
    [InlineData("cv.docx", "PK\u0003\u0004 but not really a zip archive")]
    public Task Rejects_a_corrupt_file(string fileName, string content) =>
        AssertRejected(fileName, Encoding.ASCII.GetBytes(content), HttpStatusCode.BadRequest, "could not be read");

    [Fact]
    public async Task Caps_the_stored_text()
    {
        var client = await SignIn("a");

        var response = await Upload(client, "long.docx", TestFiles.Docx(new string('x', 100_000)));

        var resume = await client.GetFromJsonAsync<ResumeDetail>(response.Headers.Location);
        Assert.Equal(ResumeTextExtractor.MaxTextLength, resume!.ExtractedText.Length);
    }

    [Fact]
    public async Task Lists_own_resumes_newest_first()
    {
        var client = await SignIn("a");
        await Upload(client, "first.pdf", TestFiles.Pdf(ResumeLines));
        await Upload(client, "second.docx", TestFiles.Docx(ResumeLines));

        var resumes = await client.GetFromJsonAsync<ResumeSummary[]>("/api/resumes");

        Assert.Equal(["second.docx", "first.pdf"], resumes!.Select(resume => resume.FileName));
    }

    [Fact]
    public async Task Another_users_resume_looks_like_a_missing_one()
    {
        var userA = await SignIn("a");
        var userB = await SignIn("b");
        var url = (await Upload(userB, "b.pdf", TestFiles.Pdf(ResumeLines))).Headers.Location;

        Assert.Equal(HttpStatusCode.NotFound, (await userA.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userA.DeleteAsync(url)).StatusCode);
        Assert.Empty((await userA.GetFromJsonAsync<ResumeSummary[]>("/api/resumes"))!);

        // It is still there for its owner, who can delete it.
        Assert.Equal(HttpStatusCode.OK, (await userB.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await userB.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData("../../etc/My CV.pdf", "My CV.pdf")]
    [InlineData(@"C:\Users\jane\cv.PDF", "cv.pdf")]
    [InlineData("a<b>\u0000\u202Efdp.pdf", "abfdp.pdf")]
    [InlineData("..pdf", "resume.pdf")]
    public void Sanitizes_file_names(string input, string expected) =>
        Assert.Equal(expected, ResumeFileName.Sanitize(input, ".pdf"));

    private async Task<HttpClient> SignIn(string user)
    {
        var client = _app.CreateClient(_clientOptions);
        var response = await client.PostAsJsonAsync(
            "/api/auth/google", new GoogleLoginRequest($"{_subjectPrefix}-{user}"));
        response.EnsureSuccessStatusCode();
        return client;
    }

    private static Task<HttpResponseMessage> Upload(HttpClient client, string fileName, byte[] content) =>
        client.PostAsync("/api/resumes",
            new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } });

    private async Task AssertRejected(string fileName, byte[] content, HttpStatusCode status, string message)
    {
        var client = await SignIn("a");

        var response = await Upload(client, fileName, content);

        Assert.Equal(status, response.StatusCode);
        Assert.Contains(message, await response.Content.ReadAsStringAsync());
        Assert.Empty((await client.GetFromJsonAsync<ResumeSummary[]>("/api/resumes"))!);
    }
}
