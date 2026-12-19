using System.Text.Json;
using System.Text.Json.Serialization;

namespace MockInterview.Api.Llm;

/// <summary>Runs a prompt and turns the answer into a validated object, retrying once if it is invalid.</summary>
public class StructuredLlm(ILlmClient llm, PromptLibrary prompts, ILogger<StructuredLlm> logger)
{
    /// <summary>Strict: missing, null and unknown enum values are errors instead of silently becoming defaults.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <param name="validate">Throws <see cref="InvalidLlmOutputException"/> (see <see cref="Require"/>).</param>
    public async Task<T> GenerateAsync<T>(
        string promptName, IReadOnlyDictionary<string, string> values, Action<T> validate)
    {
        var request = await prompts.BuildAsync(promptName, values);
        try
        {
            return await TryGenerateAsync(request, validate);
        }
        catch (InvalidLlmOutputException e)
        {
            logger.LogWarning("Invalid output for {Prompt}, retrying once: {Reason}", promptName, e.Message);
            return await TryGenerateAsync(request, validate);
        }
    }

    public static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidLlmOutputException(message);
        }
    }

    /// <summary>Not blank, and without NUL characters, which Postgres can't store.</summary>
    public static bool IsUsable(string? text) => !string.IsNullOrWhiteSpace(text) && !text.Contains('\0');

    private async Task<T> TryGenerateAsync<T>(LlmRequest request, Action<T> validate)
    {
        var json = await llm.GenerateJsonAsync(request);
        T result;
        try
        {
            result = JsonSerializer.Deserialize<T>(json, JsonOptions)
                ?? throw new InvalidLlmOutputException("The output is null.");
        }
        catch (JsonException e)
        {
            throw new InvalidLlmOutputException($"The output does not match the schema at '{e.Path}'.", e);
        }

        validate(result);
        return result;
    }
}
