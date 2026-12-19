using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Tests;

public class GeminiClientTests
{
    private const string ApiKey = "test-api-key";

    private readonly StubHandler _handler = new();
    private readonly ListLogger _logger = new();

    [Fact]
    public async Task Sends_the_request_and_returns_the_output_text()
    {
        _handler.Body = """
            {"status":"completed","steps":[
              {"type":"thought","signature":"abc"},
              {"type":"model_output","content":[{"type":"text","text":"{\"a\":"},{"type":"text","text":"1}"}]}]}
            """;

        Assert.Equal("""{"a":1}""", await Generate(ApiKey));

        Assert.Equal(ApiKey, Assert.Single(_handler.Request!.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain(ApiKey, _handler.Request.RequestUri!.ToString());
        var sent = JsonDocument.Parse(_handler.RequestBody!).RootElement;
        Assert.Equal("test-model", sent.GetProperty("model").GetString());
        Assert.False(sent.GetProperty("store").GetBoolean());
        Assert.Equal("system", sent.GetProperty("system_instruction").GetString());
        Assert.Equal("input", sent.GetProperty("input").GetString());
        Assert.Equal("object",
            sent.GetProperty("response_format").GetProperty("schema").GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("""{"status":"incomplete","steps":[]}""")]
    [InlineData("""{"status":"completed","steps":[]}""")]
    [InlineData("not JSON")]
    public async Task Unusable_responses_are_invalid_output(string body)
    {
        _handler.Body = body;

        await Assert.ThrowsAsync<InvalidLlmOutputException>(() => Generate(ApiKey));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Check the API key")]
    [InlineData(HttpStatusCode.TooManyRequests, "usage limit")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "temporarily unavailable")]
    public async Task Errors_never_reveal_the_api_key(HttpStatusCode status, string expected)
    {
        _handler.Status = status;
        _handler.Body = $$$"""{"error":{"code":"some_code","message":"Bad key {{{ApiKey}}}"}}""";

        var exception = await Assert.ThrowsAsync<LlmUnavailableException>(() => Generate(ApiKey));

        Assert.Contains(expected, exception.Message);
        Assert.DoesNotContain(ApiKey, exception.ToString());
        Assert.Contains("some_code", Assert.Single(_logger.Messages));
        Assert.DoesNotContain(ApiKey, _logger.Messages[0]);
    }

    [Fact]
    public async Task Logs_the_reason_for_an_invalid_api_key()
    {
        _handler.Status = HttpStatusCode.BadRequest;
        _handler.Body = """
            [{"error":{"code":400,"message":"API key not valid.","status":"INVALID_ARGUMENT","details":[
              {"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"API_KEY_INVALID"}]}}]
            """;

        var exception = await Assert.ThrowsAsync<LlmUnavailableException>(() => Generate(ApiKey));

        Assert.Contains("Check the API key", exception.Message);
        Assert.Contains("API_KEY_INVALID", Assert.Single(_logger.Messages));
    }

    [Fact]
    public async Task A_missing_api_key_is_reported_without_calling_the_service()
    {
        var exception = await Assert.ThrowsAsync<LlmUnavailableException>(() => Generate(""));

        Assert.Contains("Llm:ApiKey", exception.Message);
        Assert.Null(_handler.Request);
    }

    private Task<string> Generate(string apiKey)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Llm:ApiKey"] = apiKey, ["Llm:Model"] = "test-model" }).Build();
        return new GeminiClient(new HttpClient(_handler), configuration, _logger)
            .GenerateJsonAsync(new LlmRequest("test", "system", "input", JsonElement.Parse("""{"type":"object"}""")));
    }

    private class StubHandler : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Body { get; set; } = "";
        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(Status) { Content = new StringContent(Body) };
        }
    }

    private class ListLogger : ILogger<GeminiClient>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception) + exception);
    }
}
