using ME.Copilot.Blazor.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ME.Copilot.Tests.Blazor;

public sealed class CopilotMarkdownRendererTests
{
    [Theory]
    [InlineData("https://example.com")]
    [InlineData("HTTPS://EXAMPLE.COM/docs?page=1#top")]
    [InlineData("/")]
    [InlineData("/orders/42")]
    [InlineData("/products?tab=active")]
    public void IsSafeHref_SafeUrls_ReturnsTrue(string href)
    {
        Assert.True(CopilotMarkdownRenderer.IsSafeHref(href));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("JAVASCRIPT:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("//evil.example.com/phish")]
    [InlineData("https://example.com/has space")]
    [InlineData("https://example.com/has\nnewline")]
    public void IsSafeHref_UnsafeUrls_ReturnsFalse(string? href)
    {
        Assert.False(CopilotMarkdownRenderer.IsSafeHref(href));
    }

    [Fact]
    public void Parse_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Empty(CopilotMarkdownRenderer.Parse(null));
        Assert.Empty(CopilotMarkdownRenderer.Parse(string.Empty));
    }

    [Fact]
    public void Parse_RecognizesAllBlockTypes()
    {
        var markdown = """
            # Title
            ###### Deep Heading

            First paragraph line 1
            First paragraph line 2

            > Quoted text

            ---

            - Bullet 1
            * Bullet 2

            1. Number 1
            2) Number 2

            ```csharp
            var x = 1;
            ```
            """;

        var blocks = CopilotMarkdownRenderer.Parse(markdown);

        Assert.Equal(8, blocks.Count);
        Assert.Equal(CopilotMarkdownBlockKind.Heading, blocks[0].Kind);
        Assert.Equal(1, blocks[0].Level);
        Assert.Equal("Title", blocks[0].Text);

        Assert.Equal(CopilotMarkdownBlockKind.Heading, blocks[1].Kind);
        Assert.Equal(4, blocks[1].Level); // clamped at 4
        Assert.Equal("Deep Heading", blocks[1].Text);

        Assert.Equal(CopilotMarkdownBlockKind.Paragraph, blocks[2].Kind);
        Assert.Equal("First paragraph line 1\nFirst paragraph line 2", blocks[2].Text);

        Assert.Equal(CopilotMarkdownBlockKind.Blockquote, blocks[3].Kind);
        Assert.Equal("Quoted text", blocks[3].Text);

        Assert.Equal(CopilotMarkdownBlockKind.HorizontalRule, blocks[4].Kind);

        Assert.Equal(CopilotMarkdownBlockKind.BulletList, blocks[5].Kind);
        Assert.Equal(["Bullet 1", "Bullet 2"], blocks[5].Items);

        Assert.Equal(CopilotMarkdownBlockKind.NumberedList, blocks[6].Kind);
        Assert.Equal(["Number 1", "Number 2"], blocks[6].Items);

        Assert.Equal(CopilotMarkdownBlockKind.CodeBlock, blocks[7].Kind);
        Assert.Equal("csharp", blocks[7].Language);
        Assert.Equal("var x = 1;", blocks[7].Text);
    }

    [Fact]
    public async Task Render_SafeLinks_EmitAnchorWithExpectedAttributes()
    {
        var html = await RenderMarkdownAsync("Visit [Docs](https://example.com/docs) or [Order](/orders/42).");

        Assert.Contains("<a class=\"copilot-md-link\" href=\"https://example.com/docs\" rel=\"noopener noreferrer\" target=\"_blank\">Docs</a>", html);
        Assert.Contains("<a class=\"copilot-md-link\" href=\"/orders/42\" rel=\"noopener noreferrer\">Order</a>", html);
        Assert.DoesNotContain("href=\"/orders/42\" rel=\"noopener noreferrer\" target=\"_blank\"", html);
    }

    [Fact]
    public async Task Render_UnsafeLinks_RejectsJavascriptAndDataUrls()
    {
        var html = await RenderMarkdownAsync(
            "Click [BadJs](javascript:alert(1)) and [BadData](data:text/html,<script>alert(1)</script>) and [ProtoRel](//evil.com).");

        Assert.DoesNotContain("<a ", html);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data:text/html", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("BadJs", html);
        Assert.Contains("BadData", html);
        Assert.Contains("ProtoRel", html);
    }

    [Fact]
    public async Task Render_InlineAndBlockFormatting_RendersExpectedHtml()
    {
        var markdown = """
            ## Summary

            **Bold**, *italic*, ~~deleted~~, and `inline()`.

            - Item **one**
            - Item two

            ```json
            {"ok":true}
            ```
            """;

        var html = await RenderMarkdownAsync(markdown);

        Assert.Contains("<h2 class=\"copilot-md-heading\">Summary</h2>", html);
        Assert.Contains("<strong>Bold</strong>", html);
        Assert.Contains("<em>italic</em>", html);
        Assert.Contains("<del>deleted</del>", html);
        Assert.Contains("<code class=\"copilot-md-inline-code\" dir=\"ltr\">inline()</code>", html);
        Assert.Contains("<ul class=\"copilot-md-list\">", html);
        Assert.Contains("<li>Item <strong>one</strong></li>", html);
        Assert.Contains("<span class=\"copilot-code-lang\" dir=\"ltr\">json</span>", html);
        Assert.Contains("<pre class=\"copilot-code-pre\" dir=\"ltr\"><code>{&quot;ok&quot;:true}</code></pre>", html);
    }

    [Fact]
    public async Task Render_RawHtmlAndXssPayloads_AreHtmlEncoded()
    {
        var markdown = """
            # <script>alert('h')</script>

            <img src=x onerror=alert(1)> and [<script>x</script>](https://example.com)

            ```html
            <script>alert('code')</script>
            ```
            """;

        var html = await RenderMarkdownAsync(markdown);

        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img ", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;alert(&#x27;h&#x27;)&lt;/script&gt;", html);
        Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
    }

    [Fact]
    public async Task Render_GfmTable_RendersHtmlTableAndEncodesXss()
    {
        var markdown = """
            | Product | SKU | Stock |
            | --- | --- | --- |
            | **Monitor** | `PRD-102` | 8 |
            | <script>x</script> | PRD-110 | 3 |
            """;

        var html = await RenderMarkdownAsync(markdown);

        Assert.Contains("<table class=\"copilot-md-table\">", html);
        Assert.Contains("<th dir=\"auto\">Product</th>", html);
        Assert.Contains("<strong>Monitor</strong>", html);
        Assert.Contains("<code class=\"copilot-md-inline-code\" dir=\"ltr\">PRD-102</code>", html);
        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;x&lt;/script&gt;", html);
    }

    private static async Task<string> RenderMarkdownAsync(string? markdown)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(FragmentHost.Fragment)] = CopilotMarkdownRenderer.Render(markdown),
            });
            var output = await renderer.RenderComponentAsync<FragmentHost>(parameters);
            return output.ToHtmlString();
        });
    }

    private sealed class FragmentHost : ComponentBase
    {
        [Parameter]
        public RenderFragment? Fragment { get; set; }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            builder.AddContent(0, Fragment);
        }
    }
}
