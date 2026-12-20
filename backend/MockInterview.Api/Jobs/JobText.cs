namespace MockInterview.Api.Jobs;

/// <summary>Prepares what is known about a job for a prompt.</summary>
public static class JobText
{
    /// <summary>The longest job description that is used in a prompt or accepted from a user.</summary>
    public const int MaxDescriptionLength = 15_000;

    public const string None = "(none)";

    public static string Shorten(string description) =>
        description.Length <= MaxDescriptionLength ? description
            // Don't cut a character that takes two chars (e.g. an emoji) in half.
            : description[..(char.IsHighSurrogate(description[MaxDescriptionLength - 1])
                ? MaxDescriptionLength - 1 : MaxDescriptionLength)];

    public static string List(IEnumerable<string> skills) =>
        string.Join(", ", skills) is { Length: > 0 } list ? list : None;
}
