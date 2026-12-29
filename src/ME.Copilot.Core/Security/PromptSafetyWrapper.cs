using System.Text;
using System.Text.RegularExpressions;

namespace ME.Copilot.Core.Security;

/// <summary>
/// Wraps untrusted external data (website titles, DOM snippets, HTTP error bodies, scan findings) so
/// prompt-injection payloads stay data-only, and provides safe filename sanitization for downloads.
/// </summary>
public static class PromptSafetyWrapper
{
    private static readonly Regex UntrustedTag = new(
        @"</?untrusted_data[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex RepeatedDots = new(@"\.{2,}", RegexOptions.Compiled);

    public static string WrapUntrusted(string source, string rawContent, int maxChars = 4000)
    {
        var safeSource = SanitizeSource(source);
        var cap = Math.Max(0, maxChars);
        var content = SecretRedactor.Redact(rawContent ?? string.Empty);
        content = UntrustedTag.Replace(content, string.Empty);
        if (content.Length > cap)
            content = content[..cap];

        return $"<untrusted_data source=\"{safeSource}\">\n{content}\n</untrusted_data>";
    }

    public static string SanitizeFileName(string rawName, string defaultExtension = ".md")
    {
        var ext = string.IsNullOrWhiteSpace(defaultExtension)
            ? ".md"
            : defaultExtension.StartsWith('.') ? defaultExtension : "." + defaultExtension;

        var name = rawName ?? string.Empty;
        var lastSeparator = name.LastIndexOfAny(['/', '\\']);
        if (lastSeparator >= 0)
            name = name[(lastSeparator + 1)..];

        var builder = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            if (char.IsControl(c) || c < 0x20 || c == 0x7f)
                continue;
            if (c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
                continue;
            builder.Append(c);
        }

        var cleaned = RepeatedDots.Replace(builder.ToString(), ".");
        cleaned = cleaned.Trim().Trim('.');
        if (string.IsNullOrWhiteSpace(cleaned))
            cleaned = "download";
        if (cleaned.Length > 120)
            cleaned = cleaned[..120].Trim().Trim('.');
        if (!cleaned.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
            cleaned += ext;

        return cleaned;
    }

    private static string SanitizeSource(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return "external";

        var builder = new StringBuilder(source.Length);
        foreach (var c in source.Trim())
        {
            if (char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or ':')
                builder.Append(c);
            else
                builder.Append('_');
            if (builder.Length >= 64)
                break;
        }

        return builder.Length == 0 ? "external" : builder.ToString();
    }
}
