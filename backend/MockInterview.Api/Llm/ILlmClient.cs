using System.Text.Json;

namespace MockInterview.Api.Llm;

/// <param name="PromptName">Identifies the prompt, for logging and tests.</param>
/// <param name="Schema">JSON schema the answer has to follow.</param>
public record LlmRequest(string PromptName, string SystemInstruction, string Input, JsonElement Schema);

public interface ILlmClient
{
    /// <summary>Returns the model's answer, which should be JSON but still has to be validated.</summary>
    /// <exception cref="LlmUnavailableException">The provider could not be used at all.</exception>
    /// <exception cref="InvalidLlmOutputException">The provider answered, but without a usable result.</exception>
    Task<string> GenerateJsonAsync(LlmRequest request);
}

/// <summary>The message is shown to the user, so it must not contain secrets or provider details.</summary>
public class LlmUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public class InvalidLlmOutputException(string message, Exception? inner = null) : Exception(message, inner);
