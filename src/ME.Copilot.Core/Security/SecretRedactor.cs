using System.Text.RegularExpressions;

namespace ME.Copilot.Core.Security;

/// <summary>
/// Defense-in-depth DLP scrubber. Runs on every user message before persistence / LLM submission and on
/// every tool result before it enters LLM context.
/// </summary>
public static class SecretRedactor
{
    private const string Redacted = "[REDACTED]";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private static readonly Regex AuthorizationHeader = new(
        @"\b(Authorization\s*:\s*)(?:Bearer\s+)?[^\r\n]+", Options);

    private static readonly Regex CookieHeader = new(
        @"\b((?:Set-)?Cookie\s*:\s*)[^\r\n]+", Options);

    private static readonly Regex QuerySecret = new(
        @"([?&](?:access_token|api_key|apikey|token|key|secret|password)=)([^&#\s]*)", Options);

    private static readonly Regex JsonSecret = new(
        @"(""(?:api_?key|access_?token|password|secret|token)""\s*:\s*"")([^""]*)("")", Options);

    private static readonly Regex BearerToken = new(
        @"\bBearer\s+[A-Za-z0-9\-._~+/]+=*", Options);

    private static readonly Regex Jwt = new(
        @"\beyJ[A-Za-z0-9_-]*\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*", Options);

    private static readonly Regex ProviderKey = new(
        @"\b(?:(?:sk-(?:ant-|proj-|or-)?[A-Za-z0-9_-]{8,})|(?:gh[pousr]_[A-Za-z0-9]{8,}))", Options);

    public static string Redact(string? input) => Redact(input, extraPatterns: null);

    public static string Redact(string? input, IEnumerable<Regex>? extraPatterns)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var text = input;
        text = AuthorizationHeader.Replace(text, "$1" + Redacted);
        text = CookieHeader.Replace(text, "$1" + Redacted);
        text = QuerySecret.Replace(text, "$1" + Redacted);
        text = JsonSecret.Replace(text, "$1" + Redacted + "$3");
        text = BearerToken.Replace(text, "Bearer " + Redacted);
        text = Jwt.Replace(text, Redacted);
        text = ProviderKey.Replace(text, Redacted);

        if (extraPatterns is not null)
        {
            foreach (var pattern in extraPatterns)
            {
                if (pattern is not null)
                    text = pattern.Replace(text, Redacted);
            }
        }

        return text;
    }
}
