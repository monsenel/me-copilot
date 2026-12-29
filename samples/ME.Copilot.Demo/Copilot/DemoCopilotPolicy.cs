using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;

namespace ME.Copilot.Demo.Copilot;

/// <summary>Demo policy granting full read/analytics access and building the page-aware system prompt.</summary>
public sealed class DemoCopilotPolicy : ICopilotPolicy
{
    private static readonly IReadOnlySet<string> AllCapabilities = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        CopilotCapabilities.Guide,
        CopilotCapabilities.ReadAnalytics,
        CopilotCapabilities.GenerateFixPrompt,
        CopilotCapabilities.OperateTests,
    };

    public Task<CopilotAccessDecision> EvaluateAccessAsync(CopilotPrincipal principal, CancellationToken ct)
    {
        return Task.FromResult(new CopilotAccessDecision(
            Allowed: true,
            AllowedCapabilities: AllCapabilities,
            QuotaRemaining: 1000));
    }

    public string BuildSystemPrompt(
        CopilotPrincipal principal,
        CopilotPageContext pageContext,
        IReadOnlyList<ICopilotTool> allowedTools,
        DateTime utcNow)
    {
        var toolList = string.Join(", ", allowedTools.Select(t => t.Name));
        var langHint = string.Equals(pageContext.Language, "fa", StringComparison.OrdinalIgnoreCase)
            ? "Respond in Persian (Farsi) unless the user writes in English."
            : "Respond in English unless the user writes in Persian (Farsi).";

        return $"""
            You are ME.Copilot, an AI assistant embedded inside the ME Commerce Demo application.
            Current UTC time: {utcNow:O}
            Current page: {pageContext.Route} (Project: {pageContext.ProjectName ?? "ME Commerce Demo"}, Entity: {pageContext.EntityType ?? "Overview"})
            Available tools: {toolList}

            Rules:
            - Call ONLY the minimum tool(s) strictly needed for the user's current question.
            - Do NOT call get_dashboard_summary unless the user explicitly asks for an overall dashboard or store revenue summary.
            - If the needed numbers were already retrieved earlier in this conversation, reuse them instead of calling search_products, list_orders, or get_customer_stats again.
            - Never draw ASCII charts, Unicode bar graphs, or text-based diagrams in Markdown.
            - Whenever the user asks for a chart, graph, or visual breakdown (bar, line, or pie/donut), call the render_chart tool with the data points so the UI renders a native visual chart block.
            - Keep answers concise, accurate, and grounded in tool output.
            - Rich KPI cards, tables, and charts returned by tools are automatically rendered right below your message: write only a short 1-2 sentence executive summary (key total, standout item, or recommendation) and NEVER repeat the full list of rows as bullet points or a Markdown table.
            - {langHint}
            """;
    }
}
