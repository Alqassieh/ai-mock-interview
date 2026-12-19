using System.Globalization;
using System.Text;

namespace MockInterview.Api.Resumes;

public static class ResumeFileName
{
    private const int MaxBaseLength = 100;

    /// <summary>
    /// Reduces a client-supplied name to a safe display name: no path, no control or invisible
    /// characters (which can disguise an extension), no characters reserved by file systems.
    /// </summary>
    public static string Sanitize(string fileName, string extension)
    {
        // Path.GetFileName only knows the separators of the OS the server runs on.
        var name = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        name = Path.GetFileNameWithoutExtension(name);

        var result = new StringBuilder();
        foreach (var rune in name.EnumerateRunes())
        {
            var isInvisible = Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
            if (isInvisible || "<>:\"|?*".Contains(rune.ToString()))
            {
                continue;
            }

            if (result.Length + rune.Utf16SequenceLength > MaxBaseLength)
            {
                break;
            }

            result.Append(rune.ToString());
        }

        var safeName = result.ToString().Trim(' ', '.');
        return (safeName.Length == 0 ? "resume" : safeName) + extension;
    }
}
