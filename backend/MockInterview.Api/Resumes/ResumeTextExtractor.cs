using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace MockInterview.Api.Resumes;

public static partial class ResumeTextExtractor
{
    public const int MaxTextLength = 20_000;

    // Limits on the work a small but hostile file can cause.
    private const int MaxPdfPages = 50;
    private const int MaxDocxCharacters = 20_000_000; // XML characters, after decompression

    // Extraction stops here; a bit above MaxTextLength because cleaning up removes whitespace.
    private const int RawTextLimit = MaxTextLength * 2;

    /// <summary>The extension matching the file's magic bytes, or null if it is neither a PDF nor a zip.</summary>
    public static string? DetectExtension(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith("%PDF-"u8))
        {
            return ".pdf";
        }

        // A DOCX is a zip archive. Whether it really holds a Word document shows when it is opened.
        return content.StartsWith("PK\u0003\u0004"u8) ? ".docx" : null;
    }

    /// <summary>Extracts cleaned-up text. Throws various exceptions if the file is corrupt.</summary>
    public static string Extract(byte[] content, string extension) =>
        Clean(extension == ".pdf" ? ExtractPdf(content) : ExtractDocx(content));

    private static string ExtractPdf(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        var text = new StringBuilder();
        var pages = Math.Min(document.NumberOfPages, MaxPdfPages);
        for (var number = 1; number <= pages && text.Length < RawTextLimit; number++)
        {
            text.Append(ContentOrderTextExtractor.GetText(document.GetPage(number))).Append('\n');
        }

        return text.ToString();
    }

    private static string ExtractDocx(byte[] content)
    {
        using var document = WordprocessingDocument.Open(
            new MemoryStream(content), false, new OpenSettings { MaxCharactersInPart = MaxDocxCharacters });
        var body = document.MainDocumentPart ?? throw new InvalidDataException("Not a Word document.");

        // Streams the XML instead of loading the whole document into memory.
        using var reader = OpenXmlReader.Create(body);
        var text = new StringBuilder();
        var fallbackDepth = 0;
        while (text.Length < RawTextLimit && reader.Read())
        {
            if (reader.ElementType == typeof(AlternateContentFallback))
            {
                fallbackDepth += reader.IsStartElement ? 1 : -1;
            }
            else if (fallbackDepth > 0)
            {
                // Repeats the content of a text box for old Word versions.
            }
            else if (reader.ElementType == typeof(Paragraph) && reader.IsEndElement)
            {
                text.Append('\n');
            }
            else if (reader.IsStartElement)
            {
                if (reader.ElementType == typeof(Text)) text.Append(reader.GetText());
                else if (reader.ElementType == typeof(TabChar)) text.Append('\t');
                else if (reader.ElementType == typeof(Break)) text.Append('\n');
            }
        }

        return text.ToString();
    }

    private static string Clean(string raw)
    {
        var text = new StringBuilder(raw.Length);
        // EnumerateRunes also replaces broken surrogates. Those and NUL can't be stored in Postgres.
        foreach (var rune in raw.ReplaceLineEndings("\n").EnumerateRunes())
        {
            if (!Rune.IsControl(rune) || rune.Value is '\n' or '\t')
            {
                text.Append(rune.ToString());
            }
        }

        var cleaned = BlankLines().Replace(text.ToString(), "\n\n").Trim();
        if (cleaned.Length <= MaxTextLength)
        {
            return cleaned;
        }

        // Don't cut a character that takes two chars (e.g. an emoji) in half.
        var end = char.IsHighSurrogate(cleaned[MaxTextLength - 1]) ? MaxTextLength - 1 : MaxTextLength;
        return cleaned[..end];
    }

    [GeneratedRegex(@"\n[ \t]*(\n[ \t]*)+")]
    private static partial Regex BlankLines();
}
