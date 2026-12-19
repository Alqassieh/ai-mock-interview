using System.Text.Json;
using System.Text.RegularExpressions;

namespace MockInterview.Api.Llm;

/// <summary>
/// Loads prompts from the Prompts folder: {name}.system.txt, {name}.input.txt and {name}.schema.json.
/// Files are read on every use, so edits apply without a restart.
/// </summary>
public partial class PromptLibrary(IWebHostEnvironment environment)
{
    public async Task<LlmRequest> BuildAsync(string name, IReadOnlyDictionary<string, string> values)
    {
        // Untrusted text is wrapped in tags containing this value. It is new for every request,
        // so the text can't guess it and close the tag early.
        var allValues = new Dictionary<string, string>(values) { ["boundary"] = Guid.NewGuid().ToString("N") };

        return new LlmRequest(
            name,
            Fill(await ReadAsync($"{name}.system.txt"), allValues),
            Fill(await ReadAsync($"{name}.input.txt"), allValues),
            JsonElement.Parse(await ReadAsync($"{name}.schema.json")));
    }

    private Task<string> ReadAsync(string file) =>
        File.ReadAllTextAsync(Path.Combine(environment.ContentRootPath, "Prompts", file));

    // A single pass, so placeholders that appear inside a value (e.g. in a resume) are left alone.
    private static string Fill(string template, Dictionary<string, string> values) =>
        Placeholder().Replace(template, match => values[match.Groups[1].Value]);

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Placeholder();
}
