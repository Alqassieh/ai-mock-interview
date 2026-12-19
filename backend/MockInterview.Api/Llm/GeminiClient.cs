using System.Net;
using System.Text.Json;

namespace MockInterview.Api.Llm;

/// <summary>Calls Gemini's Interactions API: https://ai.google.dev/gemini-api/docs/interactions</summary>
public class GeminiClient(HttpClient http, IConfiguration configuration, ILogger<GeminiClient> logger) : ILlmClient
{
    public const string ApiKeyHeader = "x-goog-api-key";

    private const string Url = "https://generativelanguage.googleapis.com/v1beta/interactions";

    public async Task<string> GenerateJsonAsync(LlmRequest request)
    {
        var apiKey = configuration["Llm:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new LlmUnavailableException("The AI service is not configured. Set Llm:ApiKey (see README).");
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, Url);
        message.Headers.Add(ApiKeyHeader, apiKey.Trim());
        message.Headers.Add("Api-Revision", "2026-05-20");
        message.Content = JsonContent.Create(new
        {
            model = configuration["Llm:Model"],
            store = false, // resumes are personal data: don't keep them on Google's servers
            system_instruction = request.SystemInstruction,
            input = request.Input,
            generation_config = new { thinking_level = "low", max_output_tokens = 16_384 },
            response_format = new { type = "text", mime_type = "application/json", schema = request.Schema },
        });

        try
        {
            using var response = await http.SendAsync(message);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw ToException(request, response.StatusCode, body);
            }

            return ReadOutput(body);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(e, "Gemini could not be reached for {Prompt}", request.PromptName);
            throw new LlmUnavailableException("The AI service did not respond. Please try again later.", e);
        }
    }

    private LlmUnavailableException ToException(LlmRequest request, HttpStatusCode status, string body)
    {
        // Only the error code is logged: the message could repeat parts of the request.
        logger.LogError("Gemini returned HTTP {Status} ({Code}) for {Prompt}",
            (int)status, ReadErrorCode(body), request.PromptName);

        return new LlmUnavailableException(status switch
        {
            HttpStatusCode.TooManyRequests => "The AI service is at its usage limit. Please try again later.",
            HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired
                or HttpStatusCode.Forbidden or HttpStatusCode.NotFound =>
                "The AI service rejected the request. Check the API key and model (details are in the API log).",
            _ => "The AI service is temporarily unavailable. Please try again later.",
        });
    }

    private static string ReadErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            // The documented format is {"error":{"code":"..."}}, but errors from Google's gateway, such as
            // an invalid key, are [{"error":{"code":400,"status":"...","details":[{"reason":"..."}]}}].
            var error = (root.ValueKind == JsonValueKind.Array ? root[0] : root).GetProperty("error");
            if (error.TryGetProperty("details", out var details))
            {
                foreach (var detail in details.EnumerateArray())
                {
                    if (detail.TryGetProperty("reason", out var reason))
                    {
                        return reason.ToString();
                    }
                }
            }

            return error.GetProperty("code").ToString();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException
            or IndexOutOfRangeException)
        {
            return "unknown";
        }
    }

    private static string ReadOutput(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var status = document.RootElement.GetProperty("status").GetString();
            if (status != "completed")
            {
                // e.g. "incomplete" when the answer was cut off, or "failed" when it was blocked
                throw new InvalidLlmOutputException($"Gemini finished with status '{status}'.");
            }

            var output = document.RootElement.GetProperty("steps").EnumerateArray()
                .Last(step => step.GetProperty("type").GetString() == "model_output");
            return string.Concat(output.GetProperty("content").EnumerateArray()
                .Where(content => content.GetProperty("type").GetString() == "text")
                .Select(content => content.GetProperty("text").GetString()));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new InvalidLlmOutputException("Gemini's response had an unexpected format.", e);
        }
    }
}
