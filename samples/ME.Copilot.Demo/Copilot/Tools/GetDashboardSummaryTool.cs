using System.Globalization;
using System.Text.Json;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;
using ME.Copilot.Demo.Data;

namespace ME.Copilot.Demo.Copilot.Tools;

/// <summary>Returns store-wide KPIs, a category revenue bar chart, and quick navigation links.</summary>
public sealed class GetDashboardSummaryTool : ICopilotTool
{
    private readonly DemoCatalogStore _catalog;

    public GetDashboardSummaryTool(DemoCatalogStore catalog) => _catalog = catalog;

    public string Name => "get_dashboard_summary";
    public string Description => "Returns key store KPIs (revenue, active orders, low-stock alerts, active customers) and a revenue-by-category chart.";
    public string ParametersJsonSchema => """{"type":"object","properties":{},"additionalProperties":false}""";
    public CopilotToolRiskTier RiskTier => CopilotToolRiskTier.ReadOnly;
    public string RequiredCapability => CopilotCapabilities.ReadAnalytics;

    public Task<CopilotToolOutput> ExecuteAsync(CopilotToolContext ctx, JsonElement arguments, CancellationToken ct)
    {
        var revenue = _catalog.TotalRevenue;
        var activeOrders = _catalog.ActiveOrdersCount;
        var lowStock = _catalog.LowOrOutOfStockCount;
        var activeCustomers = _catalog.ActiveCustomersCount;

        var kpiBlock = new KpiStripBlock(
        [
            new KpiItem("Net Revenue", revenue.ToString("C0", CultureInfo.GetCultureInfo("en-US")), "good", "+14.2%"),
            new KpiItem("Active Orders", activeOrders.ToString(CultureInfo.InvariantCulture), "info"),
            new KpiItem("Low / Out of Stock", lowStock.ToString(CultureInfo.InvariantCulture), lowStock > 0 ? "warn" : "good"),
            new KpiItem("Active Customers", $"{activeCustomers}/{_catalog.Customers.Count}", "good"),
        ]);

        var categoryPoints = _catalog.RevenueByCategory()
            .OrderByDescending(kv => kv.Value)
            .Select(kv => new ChartPoint(kv.Key, (double)kv.Value, Tooltip: kv.Value.ToString("C0", CultureInfo.GetCultureInfo("en-US"))))
            .ToList();

        var chartBlock = new ChartBlock(
            ChartType: CopilotChartType.Bar,
            Title: "Estimated Revenue by Category",
            Subtitle: "Based on current demo catalog velocity",
            Series: [new ChartSeries("Revenue ($)", "accent", categoryPoints)]);

        var linksBlock = new LinkListBlock(
            "Explore Pages",
            [
                new CopilotLinkItem("Products Catalog", "/products"),
                new CopilotLinkItem("Recent Orders", "/orders"),
                new CopilotLinkItem("Customers Directory", "/customers"),
            ]);

        var summary =
            $"- **Net Revenue:** {revenue.ToString("C2", CultureInfo.GetCultureInfo("en-US"))} across {_catalog.Orders.Count} recent orders\n" +
            $"- **Active Orders:** {activeOrders} orders in Pending/Processing/Shipped status\n" +
            $"- **Inventory Alerts:** {lowStock} products are Low Stock or Out of Stock\n" +
            $"- **Customers:** {activeCustomers} of {_catalog.Customers.Count} accounts are active";

        return Task.FromResult(new CopilotToolOutput(
            LlmSummary: summary,
            VisualBlocks: [kpiBlock, chartBlock, linksBlock]));
    }
}
