using System.Text.RegularExpressions;
using ME.Copilot.Core.Security;
using Xunit;

namespace ME.Copilot.Tests.Security;

public sealed class SecretRedactorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Redact_NullOrEmpty_ReturnsEmpty(string? input)
    {
        Assert.Equal(string.Empty, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_AuthorizationHeaders_RedactsValuesAndPreservesOtherLines()
    {
        var input = "GET /api/orders HTTP/1.1\nAuthorization: Bearer super-secret-token\nHost: example.com\nauthorization: Basic dXNlcjpwYXNz";

        var result = SecretRedactor.Redact(input);

        Assert.Contains("Authorization: [REDACTED]", result);
        Assert.Contains("authorization: [REDACTED]", result);
        Assert.Contains("Host: example.com", result);
        Assert.DoesNotContain("super-secret-token", result);
        Assert.DoesNotContain("dXNlcjpwYXNz", result);
    }

    [Fact]
    public void Redact_CookieAndSetCookieHeaders_RedactsValues()
    {
        var input = "Cookie: session_id=abc123; theme=dark\nSet-Cookie: sid=xyz789; HttpOnly; Secure\nContent-Type: application/json";

        var result = SecretRedactor.Redact(input);

        Assert.Contains("Cookie: [REDACTED]", result);
        Assert.Contains("Set-Cookie: [REDACTED]", result);
        Assert.Contains("Content-Type: application/json", result);
        Assert.DoesNotContain("abc123", result);
        Assert.DoesNotContain("xyz789", result);
    }

    [Theory]
    [InlineData("https://api.example.com/v1?access_token=tok123&page=2", "https://api.example.com/v1?access_token=[REDACTED]&page=2")]
    [InlineData("https://api.example.com/v1?page=1&api_key=mykey999#section", "https://api.example.com/v1?page=1&api_key=[REDACTED]#section")]
    [InlineData("https://api.example.com/v1?apikey=abc&token=def&key=ghi", "https://api.example.com/v1?apikey=[REDACTED]&token=[REDACTED]&key=[REDACTED]")]
    [InlineData("https://api.example.com/v1?secret=s1&password=p2", "https://api.example.com/v1?secret=[REDACTED]&password=[REDACTED]")]
    public void Redact_QueryStringSecrets_RedactsOnlySecretParameters(string input, string expected)
    {
        Assert.Equal(expected, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_JsonSecrets_RedactsSecretFieldsAndPreservesNonSecretFields()
    {
        var input = """{"user":"alice","api_key":"k1","apiKey":"k2","access_token":"t1","accessToken":"t2","password":"pw","secret":"sc","token":"tk"}""";

        var result = SecretRedactor.Redact(input);

        Assert.Contains("\"user\":\"alice\"", result);
        Assert.Contains("\"api_key\":\"[REDACTED]\"", result);
        Assert.Contains("\"apiKey\":\"[REDACTED]\"", result);
        Assert.Contains("\"access_token\":\"[REDACTED]\"", result);
        Assert.Contains("\"accessToken\":\"[REDACTED]\"", result);
        Assert.Contains("\"password\":\"[REDACTED]\"", result);
        Assert.Contains("\"secret\":\"[REDACTED]\"", result);
        Assert.Contains("\"token\":\"[REDACTED]\"", result);
        Assert.DoesNotContain("\"k1\"", result);
        Assert.DoesNotContain("\"pw\"", result);
    }

    [Fact]
    public void Redact_StandaloneBearerToken_RedactsToken()
    {
        var input = "Use Bearer abcDEF123_456-789.xyz== to authenticate.";

        var result = SecretRedactor.Redact(input);

        Assert.Equal("Use Bearer [REDACTED] to authenticate.", result);
    }

    [Fact]
    public void Redact_Jwt_RedactsEntireToken()
    {
        var jwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U";
        var input = $"Token was {jwt} in the payload.";

        var result = SecretRedactor.Redact(input);

        Assert.Equal("Token was [REDACTED] in the payload.", result);
    }

    [Theory]
    [InlineData("sk-1234567890abcdef")]
    [InlineData("sk-ant-api03-abcdef123456")]
    [InlineData("sk-proj-abcdef1234567890")]
    [InlineData("sk-or-v1-abcdef1234567890")]
    [InlineData("ghp_1234567890abcdef")]
    [InlineData("gho_1234567890abcdef")]
    [InlineData("ghu_1234567890abcdef")]
    [InlineData("ghs_1234567890abcdef")]
    [InlineData("ghr_1234567890abcdef")]
    public void Redact_ProviderKeys_RedactsKey(string providerKey)
    {
        var input = $"Configured key: {providerKey} for service.";

        var result = SecretRedactor.Redact(input);

        Assert.Equal("Configured key: [REDACTED] for service.", result);
    }

    [Fact]
    public void Redact_NormalText_IsPreservedUnchanged()
    {
        var input = "Order #42 for customer Ali at https://shop.example.com/orders?page=3&sort=desc succeeded. وضعیت سفارش: تایید شده.";

        var result = SecretRedactor.Redact(input);

        Assert.Equal(input, result);
    }

    [Fact]
    public void Redact_ExtraPatterns_RedactsCustomHostTokens()
    {
        var customPattern = new Regex(@"\bmyhost_[A-Za-z0-9]{8,}", RegexOptions.CultureInvariant);
        var input = "Host token: myhost_1234567890 and normal text.";

        var result = SecretRedactor.Redact(input, [customPattern]);

        Assert.Equal("Host token: [REDACTED] and normal text.", result);
    }
}
