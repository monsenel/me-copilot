using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace ME.Copilot.Blazor.Services;

public enum CopilotMarkdownBlockKind
{
    Paragraph,
    Heading,
    CodeBlock,
    BulletList,
    NumberedList,
    Blockquote,
    HorizontalRule,
    Table,
}

public sealed record CopilotMarkdownBlock(
    CopilotMarkdownBlockKind Kind,
    string Text,
    int Level = 0,
    string? Language = null,
    IReadOnlyList<string>? Items = null,
    IReadOnlyList<string>? Headers = null,
    IReadOnlyList<IReadOnlyList<string>>? Rows = null);

/// <summary>
/// Strict, XSS-safe Markdown-to-RenderFragment renderer. It never passes raw HTML through: every
/// character is emitted via <see cref="RenderTreeBuilder.AddContent(string)"/> (Blazor HTML-encodes it)
/// and links are only emitted for safe relative ('/…') or 'https://' URLs.
/// </summary>
public static class CopilotMarkdownRenderer
{
    private const int MaxInlineDepth = 8;
    private static readonly Regex HeadingPattern = new(@"^(#{1,6})\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex BulletPattern = new(@"^\s*[-*+]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex NumberedPattern = new(@"^\s*\d+[.)]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex HorizontalRulePattern = new(@"^\s*(?:[-*_]\s*){3,}$", RegexOptions.Compiled);
    private static readonly Regex BlockquotePattern = new(@"^\s*>\s?(.*)$", RegexOptions.Compiled);
    private static readonly Regex TableSeparatorPattern = new(@"^\s*\|?\s*:?-{3,}:?\s*(?:\|\s*:?-{3,}:?\s*)+\|?\s*$", RegexOptions.Compiled);

    public static bool IsSafeHref(string? href)
    {
        if (string.IsNullOrWhiteSpace(href))
            return false;
        var value = href.Trim();
        if (value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
            return false;
        if (value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal))
            return true;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<CopilotMarkdownBlock> Parse(string? markdown)
    {
        var blocks = new List<CopilotMarkdownBlock>();
        if (string.IsNullOrEmpty(markdown))
            return blocks;

        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var paragraph = new List<string>();
        var quoteLines = new List<string>();
        var code = new List<string>();
        var listItems = new List<string>();
        var listKind = CopilotMarkdownBlockKind.BulletList;
        var inCode = false;
        var codeLanguage = string.Empty;

        void FlushParagraph()
        {
            if (paragraph.Count == 0)
                return;
            blocks.Add(new CopilotMarkdownBlock(CopilotMarkdownBlockKind.Paragraph, string.Join('\n', paragraph)));
            paragraph.Clear();
        }

        void FlushQuote()
        {
            if (quoteLines.Count == 0)
                return;
            blocks.Add(new CopilotMarkdownBlock(CopilotMarkdownBlockKind.Blockquote, string.Join('\n', quoteLines)));
            quoteLines.Clear();
        }

        void FlushList()
        {
            if (listItems.Count == 0)
                return;
            blocks.Add(new CopilotMarkdownBlock(listKind, string.Empty, Items: listItems.ToArray()));
            listItems.Clear();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i];
            var line = rawLine.TrimEnd();
            var trimmed = line.TrimStart();

            if (inCode)
            {
                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    blocks.Add(new CopilotMarkdownBlock(
                        CopilotMarkdownBlockKind.CodeBlock,
                        string.Join('\n', code),
                        Language: string.IsNullOrWhiteSpace(codeLanguage) ? null : codeLanguage));
                    code.Clear();
                    inCode = false;
                    codeLanguage = string.Empty;
                }
                else
                {
                    code.Add(line);
                }
                continue;
            }

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph();
                FlushQuote();
                FlushList();
                inCode = true;
                codeLanguage = trimmed[3..].Trim();
                continue;
            }

            if (trimmed.Length == 0)
            {
                FlushParagraph();
                FlushQuote();
                FlushList();
                continue;
            }

            if (HorizontalRulePattern.IsMatch(line))
            {
                FlushParagraph();
                FlushQuote();
                FlushList();
                blocks.Add(new CopilotMarkdownBlock(CopilotMarkdownBlockKind.HorizontalRule, string.Empty));
                continue;
            }

            var heading = HeadingPattern.Match(trimmed);
            if (heading.Success)
            {
                FlushParagraph();
                FlushQuote();
                FlushList();
                blocks.Add(new CopilotMarkdownBlock(
                    CopilotMarkdownBlockKind.Heading,
                    heading.Groups[2].Value.Trim(),
                    Level: Math.Min(heading.Groups[1].Value.Length, 4)));
                continue;
            }

            var quote = BlockquotePattern.Match(line);
            if (quote.Success)
            {
                FlushParagraph();
                FlushList();
                quoteLines.Add(quote.Groups[1].Value.Trim());
                continue;
            }

            var bullet = BulletPattern.Match(line);
            if (bullet.Success)
            {
                FlushParagraph();
                FlushQuote();
                if (listItems.Count > 0 && listKind != CopilotMarkdownBlockKind.BulletList)
                    FlushList();
                listKind = CopilotMarkdownBlockKind.BulletList;
                listItems.Add(bullet.Groups[1].Value.Trim());
                continue;
            }

            var numbered = NumberedPattern.Match(line);
            if (numbered.Success)
            {
                FlushParagraph();
                FlushQuote();
                if (listItems.Count > 0 && listKind != CopilotMarkdownBlockKind.NumberedList)
                    FlushList();
                listKind = CopilotMarkdownBlockKind.NumberedList;
                listItems.Add(numbered.Groups[1].Value.Trim());
                continue;
            }

            if (i + 1 < lines.Length && TryParseTableHeader(trimmed, lines[i + 1].Trim(), out var headers))
            {
                FlushParagraph();
                FlushQuote();
                FlushList();
                i++; // Consume separator line.

                var tableRows = new List<IReadOnlyList<string>>();
                while (i + 1 < lines.Length)
                {
                    var nextTrimmed = lines[i + 1].Trim();
                    if (nextTrimmed.Length == 0 || !nextTrimmed.Contains('|', StringComparison.Ordinal))
                        break;
                    var cells = SplitTableRow(nextTrimmed);
                    if (cells.Count == 0)
                        break;
                    while (cells.Count < headers.Count)
                        cells.Add(string.Empty);
                    if (cells.Count > headers.Count)
                        cells = cells.Take(headers.Count).ToList();
                    tableRows.Add(cells);
                    i++;
                }

                blocks.Add(new CopilotMarkdownBlock(
                    CopilotMarkdownBlockKind.Table,
                    string.Empty,
                    Headers: headers,
                    Rows: tableRows));
                continue;
            }

            FlushQuote();
            FlushList();
            paragraph.Add(trimmed);
        }

        if (inCode)
        {
            blocks.Add(new CopilotMarkdownBlock(
                CopilotMarkdownBlockKind.CodeBlock,
                string.Join('\n', code),
                Language: string.IsNullOrWhiteSpace(codeLanguage) ? null : codeLanguage));
        }
        FlushParagraph();
        FlushQuote();
        FlushList();
        return blocks;
    }

    public static RenderFragment Render(string? markdown, CopilotStrings? strings = null) => builder =>
    {
        var seq = 0;
        var copyLabel = strings?.FileCopy ?? "Copy";
        var copiedLabel = strings?.FileCopied ?? "Copied";

        foreach (var block in Parse(markdown))
        {
            switch (block.Kind)
            {
                case CopilotMarkdownBlockKind.Heading:
                    var level = Math.Clamp(block.Level, 1, 4);
                    builder.OpenElement(seq++, $"h{level}");
                    builder.AddAttribute(seq++, "class", "copilot-md-heading");
                    RenderInline(builder, block.Text, ref seq, 0);
                    builder.CloseElement();
                    break;

                case CopilotMarkdownBlockKind.Paragraph:
                    builder.OpenElement(seq++, "p");
                    builder.AddAttribute(seq++, "class", "copilot-md-paragraph");
                    RenderLines(builder, block.Text, ref seq);
                    builder.CloseElement();
                    break;

                case CopilotMarkdownBlockKind.Blockquote:
                    builder.OpenElement(seq++, "blockquote");
                    builder.AddAttribute(seq++, "class", "copilot-md-quote");
                    RenderLines(builder, block.Text, ref seq);
                    builder.CloseElement();
                    break;

                case CopilotMarkdownBlockKind.HorizontalRule:
                    builder.OpenElement(seq++, "hr");
                    builder.AddAttribute(seq++, "class", "copilot-md-hr");
                    builder.CloseElement();
                    break;

                case CopilotMarkdownBlockKind.Table:
                    builder.OpenElement(seq++, "div");
                    builder.AddAttribute(seq++, "class", "copilot-md-table-wrap");
                    builder.OpenElement(seq++, "table");
                    builder.AddAttribute(seq++, "class", "copilot-md-table");

                    if (block.Headers is { Count: > 0 })
                    {
                        builder.OpenElement(seq++, "thead");
                        builder.OpenElement(seq++, "tr");
                        foreach (var header in block.Headers)
                        {
                            builder.OpenElement(seq++, "th");
                            builder.AddAttribute(seq++, "dir", "auto");
                            RenderInline(builder, header, ref seq, 0);
                            builder.CloseElement();
                        }
                        builder.CloseElement();
                        builder.CloseElement();
                    }

                    if (block.Rows is { Count: > 0 })
                    {
                        builder.OpenElement(seq++, "tbody");
                        foreach (var row in block.Rows)
                        {
                            builder.OpenElement(seq++, "tr");
                            foreach (var cell in row)
                            {
                                builder.OpenElement(seq++, "td");
                                builder.AddAttribute(seq++, "dir", "auto");
                                RenderInline(builder, cell, ref seq, 0);
                                builder.CloseElement();
                            }
                            builder.CloseElement();
                        }
                        builder.CloseElement();
                    }

                    builder.CloseElement();
                    builder.CloseElement();
                    break;

                case CopilotMarkdownBlockKind.BulletList:
                case CopilotMarkdownBlockKind.NumberedList:
                    var tag = block.Kind == CopilotMarkdownBlockKind.BulletList ? "ul" : "ol";
                    builder.OpenElement(seq++, tag);
                    builder.AddAttribute(seq++, "class", "copilot-md-list");
                    foreach (var item in block.Items ?? Array.Empty<string>())
                    {
                        builder.OpenElement(seq++, "li");
                        RenderInline(builder, item, ref seq, 0);
                        builder.CloseElement();
                    }
                    builder.CloseElement();
                    break;

                case CopilotMarkdownBlockKind.CodeBlock:
                    builder.OpenElement(seq++, "div");
                    builder.AddAttribute(seq++, "class", "copilot-code-block");

                    builder.OpenElement(seq++, "div");
                    builder.AddAttribute(seq++, "class", "copilot-code-head");
                    builder.OpenElement(seq++, "span");
                    builder.AddAttribute(seq++, "class", "copilot-code-lang");
                    builder.AddAttribute(seq++, "dir", "ltr");
                    builder.AddContent(seq++, string.IsNullOrWhiteSpace(block.Language) ? "code" : block.Language);
                    builder.CloseElement();

                    builder.OpenElement(seq++, "button");
                    builder.AddAttribute(seq++, "type", "button");
                    builder.AddAttribute(seq++, "class", "copilot-copy-btn");
                    builder.AddAttribute(seq++, "aria-label", copyLabel);
                    builder.AddAttribute(seq++, "data-copilot-copy", block.Text);
                    builder.AddAttribute(seq++, "data-copied-label", copiedLabel);
                    builder.AddContent(seq++, copyLabel);
                    builder.CloseElement();
                    builder.CloseElement();

                    builder.OpenElement(seq++, "pre");
                    builder.AddAttribute(seq++, "class", "copilot-code-pre");
                    builder.AddAttribute(seq++, "dir", "ltr");
                    builder.OpenElement(seq++, "code");
                    builder.AddContent(seq++, block.Text);
                    builder.CloseElement();
                    builder.CloseElement();
                    builder.CloseElement();
                    break;
            }
        }
    };

    private static void RenderLines(RenderTreeBuilder builder, string? text, ref int seq)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var parts = text.Split('\n');
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
            {
                builder.OpenElement(seq++, "br");
                builder.CloseElement();
            }
            RenderInline(builder, parts[i], ref seq, 0);
        }
    }

    private static void RenderInline(RenderTreeBuilder builder, string? text, ref int seq, int depth)
    {
        if (string.IsNullOrEmpty(text))
            return;
        if (depth >= MaxInlineDepth)
        {
            builder.AddContent(seq++, text);
            return;
        }

        var buffer = new StringBuilder();
        var index = 0;
        var seqLocal = seq;

        void Flush()
        {
            if (buffer.Length == 0)
                return;
            builder.AddContent(seqLocal++, buffer.ToString());
            buffer.Clear();
        }

        while (index < text.Length)
        {
            var current = text[index];

            if (current == '`')
            {
                var close = text.IndexOf('`', index + 1);
                if (close > index)
                {
                    Flush();
                    builder.OpenElement(seqLocal++, "code");
                    builder.AddAttribute(seqLocal++, "class", "copilot-md-inline-code");
                    builder.AddAttribute(seqLocal++, "dir", "ltr");
                    builder.AddContent(seqLocal++, text[(index + 1)..close]);
                    builder.CloseElement();
                    index = close + 1;
                    continue;
                }
            }

            if (current == '*' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var close = text.IndexOf("**", index + 2, StringComparison.Ordinal);
                if (close > index + 1)
                {
                    Flush();
                    builder.OpenElement(seqLocal++, "strong");
                    RenderInline(builder, text[(index + 2)..close], ref seqLocal, depth + 1);
                    builder.CloseElement();
                    index = close + 2;
                    continue;
                }
            }

            if (current == '~' && index + 1 < text.Length && text[index + 1] == '~')
            {
                var close = text.IndexOf("~~", index + 2, StringComparison.Ordinal);
                if (close > index + 1)
                {
                    Flush();
                    builder.OpenElement(seqLocal++, "del");
                    RenderInline(builder, text[(index + 2)..close], ref seqLocal, depth + 1);
                    builder.CloseElement();
                    index = close + 2;
                    continue;
                }
            }

            if (current == '*')
            {
                var close = text.IndexOf('*', index + 1);
                if (close > index + 1)
                {
                    var inner = text[(index + 1)..close];
                    if (inner.Length > 0 && inner.All(ch => ch < 128))
                    {
                        Flush();
                        builder.OpenElement(seqLocal++, "em");
                        RenderInline(builder, inner, ref seqLocal, depth + 1);
                        builder.CloseElement();
                        index = close + 1;
                        continue;
                    }
                }
            }

            if (current == '[')
            {
                var labelEnd = text.IndexOf("](", index + 1, StringComparison.Ordinal);
                if (labelEnd > index)
                {
                    var urlEnd = text.IndexOf(')', labelEnd + 2);
                    if (urlEnd > labelEnd)
                    {
                        var label = text[(index + 1)..labelEnd];
                        var url = text[(labelEnd + 2)..urlEnd].Trim();
                        Flush();
                        if (IsSafeHref(url))
                        {
                            builder.OpenElement(seqLocal++, "a");
                            builder.AddAttribute(seqLocal++, "class", "copilot-md-link");
                            builder.AddAttribute(seqLocal++, "href", url);
                            builder.AddAttribute(seqLocal++, "rel", "noopener noreferrer");
                            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                                builder.AddAttribute(seqLocal++, "target", "_blank");
                            RenderInline(builder, label, ref seqLocal, depth + 1);
                            builder.CloseElement();
                        }
                        else
                        {
                            builder.AddContent(seqLocal++, label);
                        }
                        index = urlEnd + 1;
                        continue;
                    }
                }
            }

            buffer.Append(current);
            index++;
        }

        Flush();
        seq = seqLocal;
    }

    private static bool TryParseTableHeader(string headerLine, string separatorLine, out List<string> headers)
    {
        headers = [];
        if (string.IsNullOrWhiteSpace(headerLine)
            || !headerLine.Contains('|', StringComparison.Ordinal)
            || !TableSeparatorPattern.IsMatch(separatorLine))
        {
            return false;
        }

        var parsed = SplitTableRow(headerLine);
        var sepCount = SplitTableRow(separatorLine).Count;
        if (parsed.Count < 2 || sepCount < 2)
            return false;

        headers = parsed;
        return true;
    }

    private static List<string> SplitTableRow(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
            trimmed = trimmed[1..];
        if (trimmed.EndsWith('|'))
            trimmed = trimmed[..^1];

        return trimmed
            .Split('|')
            .Select(cell => cell.Trim())
            .ToList();
    }
}
