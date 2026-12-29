using System.Globalization;
using System.Text.Json;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;
using ME.Copilot.Demo.Data;

namespace ME.Copilot.Demo.Copilot.Tools;

/// <summary>Returns customer segment metrics, a segment donut chart, and a top-customers table.</summary>
public sealed class GetCustomerStatsTool : ICopilotTool
{
    private readonly DemoCatalogStore _catalog;

    public GetCustomerStatsTool(DemoCatalogStore catalog) => _catalog = catalog;

    public string Name => "get_customer_stats";
    public string Description => "Returns customer statistics, segment breakdown, and top accounts filtered optionally by segment (Enterprise, Pro, Growth, Starter) or active_only.";
    public string ParametersJsonSchema =>
        """{"type":"object","properties":{"segment":{"type":"string"},"active_only":{"type":"boolean"}},"additionalProperties":false}""";
    public CopilotToolRiskTier RiskTier => CopilotToolRiskTier.ReadOnly;
    public string RequiredCapability => CopilotCapabilities.ReadAnalytics;

    public Task<CopilotToolOutput> ExecuteAsync(CopilotToolContext ctx, JsonElement arguments, CancellationToken ct)
    {
        var segment = ReadOptionalString(arguments, "segment");
        var activeOnly = ReadOptionalBool(arguments, "active_only");

        var filtered = _catalog.Customers.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(segment))
            filtered = filtered.Where(c => string.Equals(c.Segment, segment, StringComparison.OrdinalIgnoreCase));
        if (activeOnly == true)
            filtered = filtered.Where(c => c.IsActive);

        var matches = filtered.OrderByDescending(c => c.TotalSpent).ToList();
        var usd = CultureInfo.GetCultureInfo("en-US");
        var totalSpend = matches.Sum(c => c.TotalSpent);

        var kpiBlock = new KpiStripBlock(
        [
            new KpiItem("Customers", matches.Count.ToString(CultureInfo.InvariantCulture), "info"),
            new KpiItem("Active", matches.Count(c => c.IsActive).ToString(CultureInfo.InvariantCulture), "good"),
            new KpiItem("Lifetime Spend", totalSpend.ToString("C0", usd), "good"),
        ]);

        var segmentPoints = _catalog.Customers
            .GroupBy(c => c.Segment)
            .Select(g => new ChartPoint(g.Key, (double)g.Sum(x => x.TotalSpent), Tooltip: g.Sum(x => x.TotalSpent).ToString("C0", usd)))
            .ToList();

        var chartBlock = new ChartBlock(
            ChartType: CopilotChartType.Donut,
            Title: "Lifetime Spend by Segment",
            Subtitle: "All customer segments",
            Series: [new ChartSeries("Spend ($)", "accent", segmentPoints)]);

        var rows = matches.Select(c => (IReadOnlyList<TableCell>)
        [
            new TableCell(c.Name, Href: "/customers"),
            new TableCell(c.Segment, Tone: SegmentTone(c.Segment)),
            new TableCell(c.City),
            new TableCell(c.TotalSpent.ToString("C0", usd), IsMonospace: true),
            new TableCell(c.IsActive ? "Active" : "Inactive", Tone: c.IsActive ? "good" : "warn"),
        ]).ToList();

        var tableBlock = new TableBlock(
            Title: string.IsNullOrWhiteSpace(segment) ? "Customer Accounts" : $"Customers — {segment}",
            Columns: ["Customer", "Segment", "City", "Total Spent", "Status"],
            Rows: rows);

        var summary = matches.Count == 0
            ? "No customers matched the requested filter."
            : $"Found **{matches.Count}** customers with **{totalSpend.ToString("C0", usd)}** combined lifetime spend. " +
              $"Top account: **{matches[0].Name}** ({matches[0].Segment}, {matches[0].TotalSpent.ToString("C0", usd)}).\n" +
              string.Join("\n", matches.Select(c =>
                  $"- {c.Name} ({c.Segment}, {c.City}, {c.TotalSpent.ToString("C0", usd)}, {(c.IsActive ? "Active" : "Inactive")})"));

        return Task.FromResult(new CopilotToolOutput(
            LlmSummary: summary,
            VisualBlocks: [kpiBlock, chartBlock, tableBlock]));
    }

    private static string SegmentTone(string segment) => segment switch
    {
        "Enterprise" => "good",
        "Pro" => "info",
        "Growth" => "neutral",
        _ => "warn",
    };

    private static string? ReadOptionalString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()?.Trim()
            : null;

    private static bool? ReadOptionalBool(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var prop)
        && prop.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? prop.GetBoolean()
            : null;
}
