using System.Globalization;
using System.Text.Json;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;
using ME.Copilot.Demo.Data;

namespace ME.Copilot.Demo.Copilot.Tools;

/// <summary>Searches and filters the demo product catalog by query, category, or stock status.</summary>
public sealed class SearchProductsTool : ICopilotTool
{
    private readonly DemoCatalogStore _catalog;

    public SearchProductsTool(DemoCatalogStore catalog) => _catalog = catalog;

    public string Name => "search_products";
    public string Description => "Searches products by optional name/SKU query, category (Electronics, Workspace, Audio, Accessories, Storage), or stock_status (In Stock, Low Stock, Out of Stock).";
    public string ParametersJsonSchema =>
        """{"type":"object","properties":{"query":{"type":"string"},"category":{"type":"string"},"stock_status":{"type":"string"}},"additionalProperties":false}""";
    public CopilotToolRiskTier RiskTier => CopilotToolRiskTier.ReadOnly;
    public string RequiredCapability => CopilotCapabilities.ReadAnalytics;

    public Task<CopilotToolOutput> ExecuteAsync(CopilotToolContext ctx, JsonElement arguments, CancellationToken ct)
    {
        var query = ReadOptionalString(arguments, "query");
        var category = ReadOptionalString(arguments, "category");
        var stockStatus = ReadOptionalString(arguments, "stock_status");

        var filtered = _catalog.Products.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(query))
        {
            filtered = filtered.Where(p =>
                p.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || p.Sku.Contains(query, StringComparison.OrdinalIgnoreCase)
                || p.Category.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(category))
            filtered = filtered.Where(p => string.Equals(p.Category, category, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(stockStatus))
            filtered = filtered.Where(p => string.Equals(p.StockStatus, stockStatus, StringComparison.OrdinalIgnoreCase));

        var matches = filtered.OrderBy(p => p.Stock).ThenBy(p => p.Name).ToList();
        var usd = CultureInfo.GetCultureInfo("en-US");

        var kpiBlock = new KpiStripBlock(
        [
            new KpiItem("Matching Products", matches.Count.ToString(CultureInfo.InvariantCulture), "info"),
            new KpiItem("Total Units", matches.Sum(p => p.Stock).ToString(CultureInfo.InvariantCulture), "neutral"),
            new KpiItem("Low / Out", matches.Count(p => p.Stock <= 10).ToString(CultureInfo.InvariantCulture),
                matches.Any(p => p.Stock <= 10) ? "warn" : "good"),
        ]);

        var rows = matches.Select(p => (IReadOnlyList<TableCell>)
        [
            new TableCell(p.Sku, IsMonospace: true, Href: "/products"),
            new TableCell(p.Name),
            new TableCell(p.Category),
            new TableCell(p.Price.ToString("C0", usd), IsMonospace: true),
            new TableCell($"{p.Stock} ({p.StockStatus})", Tone: StockTone(p.Stock)),
        ]).ToList();

        var tableBlock = new TableBlock(
            Title: string.IsNullOrWhiteSpace(stockStatus) ? "Product Catalog" : $"Products — {stockStatus}",
            Columns: ["SKU", "Product", "Category", "Price", "Stock"],
            Rows: rows);

        var summary = matches.Count == 0
            ? "No products matched the requested filter."
            : $"Found **{matches.Count}** products (total **{matches.Sum(p => p.Stock)}** units in stock). " +
              $"Lowest stock item: **{matches[0].Name}** (`{matches[0].Sku}`, {matches[0].Stock} units — {matches[0].StockStatus}).\n" +
              string.Join("\n", matches.Select(p =>
                  $"- `{p.Sku}` {p.Name} ({p.Category}, {p.Price.ToString("C0", usd)}, {p.Stock} units — {p.StockStatus})"));

        return Task.FromResult(new CopilotToolOutput(
            LlmSummary: summary,
            VisualBlocks: [kpiBlock, tableBlock]));
    }

    private static string StockTone(int stock) => stock switch
    {
        <= 0 => "bad",
        <= 10 => "warn",
        _ => "good",
    };

    private static string? ReadOptionalString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()?.Trim()
            : null;
}
