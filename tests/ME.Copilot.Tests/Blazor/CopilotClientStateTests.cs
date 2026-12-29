using ME.Copilot.Blazor.Services;
using Xunit;

namespace ME.Copilot.Tests.Blazor;

public sealed class CopilotClientStateTests
{
    [Theory]
    [InlineData("http://localhost:5088/", "/", "http://localhost:5088/")]
    [InlineData("http://localhost:5088/", null, "http://localhost:5088/")]
    [InlineData("http://localhost:5088/", "", "http://localhost:5088/")]
    [InlineData("http://localhost:5088/", "   ", "http://localhost:5088/")]
    [InlineData("http://localhost:5088/app/", "/api-host", "http://localhost:5088/api-host/")]
    [InlineData("http://localhost:5088/app/", "/api-host/", "http://localhost:5088/api-host/")]
    [InlineData("http://localhost:5088/", "https://api.example.com", "https://api.example.com/")]
    [InlineData("http://localhost:5088/", "https://api.example.com/v1", "https://api.example.com/v1/")]
    [InlineData("http://localhost:5088/", "http://127.0.0.1:7000/copilot/", "http://127.0.0.1:7000/copilot/")]
    public void ResolveBaseUri_HandlesRootRelativeAndAbsoluteHttpUrls(
        string navigationBaseUri,
        string? apiBaseUrl,
        string expected)
    {
        var resolved = CopilotClientState.ResolveBaseUri(navigationBaseUri, apiBaseUrl);

        Assert.Equal(expected, resolved.AbsoluteUri);
        Assert.NotEqual(Uri.UriSchemeFile, resolved.Scheme);
    }

    [Fact]
    public void ResolveBaseUri_WithDefaultSlash_BuildsHttpHubUriOnPosix()
    {
        var baseUri = CopilotClientState.ResolveBaseUri("http://localhost:5088/", "/");
        var hubUri = new Uri(baseUri, "hubs/copilot");

        Assert.Equal("http://localhost:5088/hubs/copilot", hubUri.AbsoluteUri);
    }
}
