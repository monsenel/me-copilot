using System.Globalization;
using System.Text.Json;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;

namespace ME.Copilot.Demo.Copilot.Tools;

/// <summary>
/// Renders a native typed <see cref="ChartBlock"/> (bar, line, or donut) in the UI so the LLM
/// never falls back to ASCII charts in Markdown.
/// </summary>
public sealed class RenderChartTool : ICopilotTool
{
    private const int MaxPoints = 20;

    public string Name => "render_chart";

    public string Description =>
        "Renders a native visual chart block (bar, line, or donut) in the UI from labeled numeric points. " +
        "Use this whenever the user asks for a bar chart, line chart, pie/donut chart, or visual comparison instead of drawing ASCII art.";

    public string ParametersJsonSchema =>
        """
        {
          "type": "object",
          "properties": {
            "chart_type": {
              "type": "string",
              "enum": ["bar", "line", "donut"],
              "description": "Chart type to render. Use 'donut' for pie/percentage breakdowns."
            },
            "title": {
              "type": "string",
              "description": "Short chart title."
            },
            "subtitle": {
              "type": "string",
              "description": "Optional subtitle describing the metric or filter."
            },
            "series_name": {
              "type": "string",
              "description": "Optional series name."
            },
            "points": {
              "type": "array",
              "description": "Ordered data points (max 20).",
              "items": {
                "type": "object",
                "properties": {
                  "label": { "type": "string" },
                  "value": { "type": "number" },
                  "tone": { "type": "string", "enum": ["accent", "pass", "warn", "fail", "info"] }
                },
                "required": ["label", "value"],
                "additionalProperties": false
              }
            }
          },
          "required": ["chart_type", "title", "points"],
          "additionalProperties": false
        }
        """;

    public CopilotToolRiskTier RiskTier => CopilotToolRiskTier.ReadOnly;
    public string RequiredCapability => CopilotCapabilities.ReadAnalytics;

    public Task<CopilotToolOutput> ExecuteAsync(CopilotToolContext ctx, JsonElement arguments, CancellationToken ct)
    {
        var chartTypeRaw = ReadOptionalString(arguments, "chart_type") ?? "bar";
        var chartType = chartTypeRaw.ToLowerInvariant() switch
        {
            "line" => CopilotChartType.Line,
            "donut" or "pie" => CopilotChartType.Donut,
            _ => CopilotChartType.Bar,
        };

        var title = ReadOptionalString(arguments, "title");
        if (string.IsNullOrWhiteSpace(title))
            title = "Chart";

        var subtitle = ReadOptionalString(arguments, "subtitle");
        var seriesName = ReadOptionalString(arguments, "series_name") ?? title;

        var points = new List<ChartPoint>();
        if (arguments.ValueKind == JsonValueKind.Object
            && arguments.TryGetProperty("points", out var pointsEl)
            && pointsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in pointsEl.EnumerateArray())
            {
                if (points.Count >= MaxPoints)
                    break;
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var label = ReadOptionalString(item, "label");
                if (string.IsNullOrWhiteSpace(label))
                    continue;

                if (!TryReadDouble(item, "value", out var value) || double.IsNaN(value) || double.IsInfinity(value))
                    continue;

                var tone = NormalizeTone(ReadOptionalString(item, "tone"));
                var tooltip = $"{label}: {value.ToString("0.##", CultureInfo.InvariantCulture)}";
                points.Add(new ChartPoint(label, value, AnomalyTone: tone, Tooltip: tooltip));
            }
        }

        if (points.Count == 0)
        {
            return Task.FromResult(new CopilotToolOutput(
                LlmSummary: "Cannot render chart: at least one valid {label, value} point is required."));
        }

        var chartBlock = new ChartBlock(
            ChartType: chartType,
            Title: title,
            Subtitle: subtitle,
            Series: [new ChartSeries(seriesName, "accent", points)]);

        var pointList = string.Join(", ", points.Select(p => $"{p.Label}={p.Value.ToString("0.##", CultureInfo.InvariantCulture)}"));
        return Task.FromResult(new CopilotToolOutput(
            LlmSummary: $"Rendered {chartType} chart '{title}' in the UI ({pointList}). Do not redraw it as ASCII or text.",
            VisualBlocks: [chartBlock]));
    }

    private static string? NormalizeTone(string? raw) => (raw ?? string.Empty).ToLowerInvariant() switch
    {
        "pass" or "good" or "green" => "pass",
        "warn" or "warning" or "amber" or "yellow" => "warn",
        "fail" or "bad" or "red" or "danger" => "fail",
        "info" or "blue" => "info",
        "accent" => "accent",
        _ => null,
    };

    private static string? ReadOptionalString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()?.Trim()
            : null;

    private static bool TryReadDouble(JsonElement root, string name, out double value)
    {
        value = 0;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var prop))
            return false;

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out value))
            return true;

        if (prop.ValueKind == JsonValueKind.String
            && double.TryParse(prop.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            return true;

        return false;
    }
}
