using System.Text.Json.Serialization;

namespace ME.Copilot.Contracts;

/// <summary>
/// The trust catalog of visual blocks. The LLM never emits raw HTML/SVG/JS; backend tools build
/// these strongly-typed records and compiled Blazor components render them.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(KpiStripBlock), "kpi_strip")]
[JsonDerivedType(typeof(ChartBlock), "chart")]
[JsonDerivedType(typeof(TableBlock), "table")]
[JsonDerivedType(typeof(FileDownloadBlock), "file_download")]
[JsonDerivedType(typeof(ActionCardBlock), "action_card")]
[JsonDerivedType(typeof(UpsellCardBlock), "upsell_card")]
[JsonDerivedType(typeof(LinkListBlock), "link_list")]
public abstract record CopilotVisualBlock;

public sealed record KpiStripBlock(IReadOnlyList<KpiItem> Items) : CopilotVisualBlock;

public sealed record KpiItem(string Label, string Value, string Tone = "neutral", string? Delta = null);

[JsonConverter(typeof(CamelCaseEnumConverter<CopilotChartType>))]
public enum CopilotChartType
{
    Line,
    Bar,
    Donut,
}

public sealed record ChartBlock(
    CopilotChartType ChartType,
    string Title,
    string? Subtitle,
    IReadOnlyList<ChartSeries> Series) : CopilotVisualBlock;

public sealed record ChartSeries(string Name, string Tone, IReadOnlyList<ChartPoint> Points);

public sealed record ChartPoint(string Label, double Value, string? AnomalyTone = null, string? Tooltip = null);

public sealed record TableBlock(
    string Title,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<TableCell>> Rows) : CopilotVisualBlock;

public sealed record TableCell(string Text, string? Tone = null, bool IsMonospace = false, string? Href = null);

public sealed record FileDownloadBlock(
    string FileName,
    string MimeType,
    string Title,
    string PreviewText,
    string Content,
    int SizeBytes) : CopilotVisualBlock;

[JsonConverter(typeof(CamelCaseEnumConverter<CopilotActionStatus>))]
public enum CopilotActionStatus
{
    Pending,
    Executing,
    Confirmed,
    Cancelled,
    Expired,
    Failed,
}

public sealed record ActionCardBlock(
    Guid PendingActionId,
    string ActionType,
    string Title,
    CopilotActionStatus Status,
    DateTime ExpiresAtUtc,
    bool TriggeredAfterUntrustedData,
    IReadOnlyList<ActionDetailItem> Details,
    string? ResultMessage = null,
    string? ResultHref = null) : CopilotVisualBlock;

public sealed record ActionDetailItem(string Label, string Value, bool IsMonospace = false, string? BadgeTone = null);

public sealed record UpsellCardBlock(
    string Title,
    string Description,
    string RequiredTier,
    string CtaLabel) : CopilotVisualBlock;

public sealed record LinkListBlock(string? Title, IReadOnlyList<CopilotLinkItem> Links) : CopilotVisualBlock;

public sealed record CopilotLinkItem(string Label, string Href);
