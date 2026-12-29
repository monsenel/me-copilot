using System.Globalization;
using System.Text.Json;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;
using ME.Copilot.Demo.Data;

namespace ME.Copilot.Demo.Copilot.Tools;

/// <summary>Lists recent demo orders with optional status and customer filters.</summary>
public sealed class ListOrdersTool : ICopilotTool
{
    private readonly DemoCatalogStore _catalog;

    public ListOrdersTool(DemoCatalogStore catalog) => _catalog = catalog;

    public string Name => "list_orders";
    public string Description => "Lists recent orders filtered optionally by status (Delivered, Shipped, Processing, Pending, Cancelled) or customer name.";
    public string ParametersJsonSchema =>
        """{"type":"object","properties":{"status":{"type":"string"},"customer":{"type":"string"}},"additionalProperties":false}""";
    public CopilotToolRiskTier RiskTier => CopilotToolRiskTier.ReadOnly;
    public string RequiredCapability => CopilotCapabilities.ReadAnalytics;

    public Task<CopilotToolOutput> ExecuteAsync(CopilotToolContext ctx, JsonElement arguments, CancellationToken ct)
    {
        var status = ReadOptionalString(arguments, "status");
        var customer = ReadOptionalString(arguments, "customer");

        var filtered = _catalog.Orders.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(status))
            filtered = filtered.Where(o => string.Equals(o.Status, status, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(customer))
            filtered = filtered.Where(o => o.CustomerName.Contains(customer, StringComparison.OrdinalIgnoreCase));

        var matches = filtered.OrderByDescending(o => o.OrderDate).ToList();
        var usd = CultureInfo.GetCultureInfo("en-US");
        var totalValue = matches.Sum(o => o.Total);

        var kpiBlock = new KpiStripBlock(
        [
            new KpiItem("Matching Orders", matches.Count.ToString(CultureInfo.InvariantCulture), "info"),
            new KpiItem("Total Value", totalValue.ToString("C0", usd), "good"),
            new KpiItem("Total Items", matches.Sum(o => o.ItemCount).ToString(CultureInfo.InvariantCulture), "neutral"),
        ]);

        var rows = matches.Select(o => (IReadOnlyList<TableCell>)
        [
            new TableCell(o.OrderId, IsMonospace: true, Href: "/orders"),
            new TableCell(o.CustomerName),
            new TableCell(o.Total.ToString("C0", usd), IsMonospace: true),
            new TableCell(o.Status, Tone: StatusTone(o.Status)),
            new TableCell(o.OrderDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), IsMonospace: true),
        ]).ToList();

        var tableBlock = new TableBlock(
            Title: string.IsNullOrWhiteSpace(status) ? "Recent Orders" : $"Orders — {status}",
            Columns: ["Order ID", "Customer", "Total", "Status", "Date"],
            Rows: rows);

        var summary = matches.Count == 0
            ? "No orders matched the requested filter."
            : $"Found **{matches.Count}** orders totaling **{totalValue.ToString("C2", usd)}**. " +
              $"Most recent: `{matches[0].OrderId}` by **{matches[0].CustomerName}** ({matches[0].Total.ToString("C0", usd)}, {matches[0].Status}).\n" +
              string.Join("\n", matches.Select(o =>
                  $"- `{o.OrderId}` {o.CustomerName} — {o.Total.ToString("C0", usd)} ({o.Status}, {o.OrderDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})"));

        return Task.FromResult(new CopilotToolOutput(
            LlmSummary: summary,
            VisualBlocks: [kpiBlock, tableBlock]));
    }

    private static string StatusTone(string status) => status switch
    {
        "Delivered" => "good",
        "Shipped" or "Processing" => "info",
        "Pending" => "warn",
        "Cancelled" => "bad",
        _ => "neutral",
    };

    private static string? ReadOptionalString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()?.Trim()
            : null;
}
