using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CallForMe.Api.Services;

/// <summary>
/// Documents a user attaches to a call (a letter, a contract, a list of questions): their text goes to the
/// assistant as reference material. Only text is kept; the files themselves are not stored.
/// </summary>
public static class CallContext
{
    /// <summary>Most text one call carries: the assistant reads it on every turn of a live call.</summary>
    public const int MaxChars = 15_000;

    /// <summary>Largest file accepted for reading.</summary>
    public const int MaxFileBytes = 10 * 1024 * 1024;

    public static readonly string[] TextExtensions = [".txt", ".md", ".csv", ".json", ".log"];

    public static bool IsSupported(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension == ".pdf" || TextExtensions.Contains(extension);
    }

    /// <summary>The text of a PDF or plain-text file, cleaned and cut to <see cref="MaxChars"/>.</summary>
    public static (string Text, bool Truncated) Extract(byte[] bytes, string fileName)
    {
        var raw = Path.GetExtension(fileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            ? PdfText(bytes)
            : Encoding.UTF8.GetString(bytes);
        var text = Clean(raw, int.MaxValue) ?? "";
        return text.Length > MaxChars ? (text[..MaxChars], true) : (text, false);
    }

    /// <summary>Context as it is stored on a call: control characters dropped, blank runs squeezed, length capped.</summary>
    public static string? Clean(string? text, int maxChars = MaxChars)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var builder = new StringBuilder(Math.Min(text.Length, maxChars));
        var newlines = 0;
        foreach (var character in text.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            if (character == '\n')
            {
                if (++newlines > 2) continue;
            }
            else if (char.IsControl(character) && character != '\t')
            {
                continue;
            }
            else
            {
                newlines = 0;
            }

            builder.Append(character);
            if (builder.Length >= maxChars) break;
        }

        var cleaned = builder.ToString().Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static string PdfText(byte[] bytes)
    {
        using var document = PdfDocument.Open(bytes);
        var builder = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            builder.AppendLine(ContentOrderTextExtractor.GetText(page));
            builder.AppendLine();
            if (builder.Length > MaxChars * 2) break;
        }

        return builder.ToString();
    }
}
