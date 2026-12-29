using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ME.Copilot.Core.Abstractions;

namespace ME.Copilot.Demo.Copilot;

public sealed class OpenAiTransportOptions
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4o-mini";
}

/// <summary>
/// Dual-mode <see cref="ICopilotLlmTransport"/>:
/// 1) Zero-config local smart router (default when no API key is configured): routes English or Persian
///    questions to the registered <see cref="ICopilotTool"/>s and streams helpful answers with visual blocks.
/// 2) OpenAI-compatible streaming client when <c>Copilot:OpenAi:ApiKey</c> is provided in appsettings.json.
/// </summary>
public sealed class DemoLlmTransport : ICopilotLlmTransport
{
    private readonly IConfiguration _configuration;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<DemoLlmTransport> _logger;

    public DemoLlmTransport(
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        ILogger<DemoLlmTransport> logger)
    {
        _configuration = configuration;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public IAsyncEnumerable<CopilotLlmEvent> StreamAsync(CopilotLlmRequest request, CancellationToken ct)
    {
        var openAi = _configuration.GetSection("Copilot:OpenAi").Get<OpenAiTransportOptions>();
        if (openAi is not null && !string.IsNullOrWhiteSpace(openAi.ApiKey))
            return StreamOpenAiAsync(request, openAi, ct);

        return StreamBuiltInDemoAsync(request, ct);
    }

    private static async IAsyncEnumerable<CopilotLlmEvent> StreamBuiltInDemoAsync(
        CopilotLlmRequest request,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var lastUserIndex = -1;
        for (var i = request.Messages.Count - 1; i >= 0; i--)
        {
            if (request.Messages[i].Role == CopilotLlmRole.User)
            {
                lastUserIndex = i;
                break;
            }
        }

        var userText = lastUserIndex >= 0 ? (request.Messages[lastUserIndex].Text ?? string.Empty) : string.Empty;
        var isPersian = ContainsPersian(userText);

        var toolResults = lastUserIndex >= 0
            ? request.Messages.Skip(lastUserIndex + 1).Where(m => m.Role == CopilotLlmRole.Tool).ToList()
            : [];

        if (toolResults.Count == 0 && request.Tools is { Count: > 0 })
        {
            var systemPrompt = request.Messages.FirstOrDefault(m => m.Role == CopilotLlmRole.System)?.Text ?? string.Empty;
            var (toolName, argsJson) = RouteToolCall(userText, systemPrompt, request.Tools);
            if (!string.IsNullOrEmpty(toolName))
            {
                yield return new CopilotLlmEvent(
                    CopilotLlmEventKind.ToolCall,
                    ToolCall: new CopilotLlmToolCall($"demo-call-{Guid.NewGuid():N}", toolName, argsJson));
                yield return new CopilotLlmEvent(CopilotLlmEventKind.Completed);
                yield break;
            }
        }

        var reply = BuildReplyText(toolResults, userText, isPersian);
        foreach (var chunk in ChunkText(reply, 28))
        {
            ct.ThrowIfCancellationRequested();
            yield return new CopilotLlmEvent(CopilotLlmEventKind.TextDelta, TextDelta: chunk);
            await Task.Delay(12, ct);
        }

        yield return new CopilotLlmEvent(CopilotLlmEventKind.Completed);
    }

    private static (string ToolName, string ArgumentsJson) RouteToolCall(
        string userText,
        string systemPrompt,
        IReadOnlyList<CopilotLlmToolDescriptor> tools)
    {
        var q = userText.ToLowerInvariant();
        bool HasTool(string name) => tools.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

        // 1. Products / inventory / stock queries (EN + FA)
        if (HasTool("search_products") && ContainsAny(q,
            "product", "catalog", "inventory", "stock", "sku", "price", "item", "headphone", "monitor", "keyboard", "ssd", "mouse", "webcam", "mic", "audio", "workspace", "storage", "accessories", "electronics",
            "محصول", "کالا", "موجودی", "انبار", "قیمت", "کمبود", "ناموجود"))
        {
            var args = new JsonObject();
            if (ContainsAny(q, "out of stock", "ناموجود"))
                args["stock_status"] = "Out of Stock";
            else if (ContainsAny(q, "low stock", "low", "کمبود", "رو به اتمام"))
                args["stock_status"] = "Low Stock";
            else if (ContainsAny(q, "in stock", "موجود"))
                args["stock_status"] = "In Stock";

            foreach (var cat in new[] { "Electronics", "Workspace", "Audio", "Accessories", "Storage" })
            {
                if (q.Contains(cat, StringComparison.OrdinalIgnoreCase))
                {
                    args["category"] = cat;
                    break;
                }
            }

            return ("search_products", args.ToJsonString());
        }

        // 2. Orders queries (EN + FA)
        if (HasTool("list_orders") && ContainsAny(q,
            "order", "orders", "shipment", "shipped", "delivered", "pending", "processing", "cancelled", "canceled",
            "سفارش", "ارسال", "تحویل", "در انتظار", "لغو", "پردازش"))
        {
            var args = new JsonObject();
            if (ContainsAny(q, "pending", "در انتظار"))
                args["status"] = "Pending";
            else if (ContainsAny(q, "processing", "پردازش"))
                args["status"] = "Processing";
            else if (ContainsAny(q, "shipped", "ارسال"))
                args["status"] = "Shipped";
            else if (ContainsAny(q, "delivered", "تحویل"))
                args["status"] = "Delivered";
            else if (ContainsAny(q, "cancelled", "canceled", "لغو"))
                args["status"] = "Cancelled";

            return ("list_orders", args.ToJsonString());
        }

        // 3. Customers queries (EN + FA)
        if (HasTool("get_customer_stats") && ContainsAny(q,
            "customer", "customers", "client", "buyer", "segment", "enterprise", "top spender", "spend", "vip",
            "مشتری", "مشتریان", "خریدار", "بخش", "سازمانی", "پرفروش"))
        {
            var args = new JsonObject();
            foreach (var seg in new[] { "Enterprise", "Pro", "Growth", "Starter" })
            {
                if (q.Contains(seg, StringComparison.OrdinalIgnoreCase))
                {
                    args["segment"] = seg;
                    break;
                }
            }

            if (ContainsAny(q, "active", "فعال"))
                args["active_only"] = true;

            return ("get_customer_stats", args.ToJsonString());
        }

        // 4. Dashboard / overview queries (EN + FA)
        if (HasTool("get_dashboard_summary") && ContainsAny(q,
            "dashboard", "overview", "summary", "revenue", "sales", "kpi", "report", "health", "status", "total",
            "داشبورد", "خلاصه", "گزارش", "درآمد", "فروش", "وضعیت", "کلی"))
        {
            return ("get_dashboard_summary", "{}");
        }

        // 5. Fallback based on active page context in system prompt
        if (systemPrompt.Contains("Current page: /products", StringComparison.OrdinalIgnoreCase) && HasTool("search_products"))
            return ("search_products", "{}");
        if (systemPrompt.Contains("Current page: /orders", StringComparison.OrdinalIgnoreCase) && HasTool("list_orders"))
            return ("list_orders", "{}");
        if (systemPrompt.Contains("Current page: /customers", StringComparison.OrdinalIgnoreCase) && HasTool("get_customer_stats"))
            return ("get_customer_stats", "{}");

        return HasTool("get_dashboard_summary")
            ? ("get_dashboard_summary", "{}")
            : (tools[0].Name, "{}");
    }

    private static string BuildReplyText(
        IReadOnlyList<CopilotLlmMessage> toolResults,
        string userText,
        bool isPersian)
    {
        if (toolResults.Count == 0)
        {
            return isPersian
                ? "سلام! من دستیار هوشمند ME.Copilot هستم. می‌توانید درباره خلاصه داشبورد، وضعیت موجودی محصولات، سفارش‌های اخیر یا آمار مشتریان بپرسید."
                : "Hi! I am ME.Copilot. Ask me about the dashboard overview, low-stock products, recent orders, or customer segments.";
        }

        var toolName = toolResults[0].ToolName ?? string.Empty;
        var summary = toolResults[0].Text ?? string.Empty;

        if (isPersian)
        {
            var header = toolName switch
            {
                "get_dashboard_summary" => "### خلاصه وضعیت فروشگاه\nداده‌های زنده فروشگاه بررسی شد و کارت‌های KPI و نمودار درآمد دسته‌بندی‌ها در بالا نمایش داده شده است:",
                "search_products" => "### وضعیت کاتالوگ و موجودی محصولات\nنتایج جست‌وجو در جدول بالا آماده شده است:",
                "list_orders" => "### فهرست سفارش‌های اخیر\nجزئیات سفارش‌های منطبق با درخواست شما در جدول بالا نمایش داده شده است:",
                "get_customer_stats" => "### آمار مشتریان و بخش‌بندی\nنمای کلی مشتریان و توزیع بخش‌ها در بلوک‌های بالا آورده شده است:",
                _ => "### نتیجه بررسی",
            };

            return $"{header}\n\n{summary}\n\nمی‌توانید فیلتر دقیق‌تری هم بپرسید (مثلاً «محصولات با موجودی کم»، «سفارش‌های در حال پردازش» یا «مشتریان Enterprise»).";
        }

        var enHeader = toolName switch
        {
            "get_dashboard_summary" => "Here is the live overview of **ME Commerce Demo** (see the KPI strip and revenue chart above):",
            "search_products" => "Here are the matching products from the catalog:",
            "list_orders" => "Here are the matching orders from the store:",
            "get_customer_stats" => "Here is the customer breakdown and top accounts:",
            _ => "Here is what I found:",
        };

        return $"{enHeader}\n\n{summary}\n\n*Tip: You can also ask follow-up questions in English or Persian, such as \"show low stock products\", \"list pending orders\", or \"show Enterprise customers\".*";
    }

    private async IAsyncEnumerable<CopilotLlmEvent> StreamOpenAiAsync(
        CopilotLlmRequest request,
        OpenAiTransportOptions options,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var baseUrl = options.BaseUrl.TrimEnd('/');
        var client = _httpClientFactory.CreateClient("CopilotOpenAi");
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions");
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        var payload = new JsonObject
        {
            ["model"] = string.IsNullOrWhiteSpace(request.Model) ? options.Model : request.Model,
            ["temperature"] = request.Temperature,
            ["stream"] = true,
            ["messages"] = SerializeMessages(request.Messages),
        };

        if (request.Tools is { Count: > 0 })
            payload["tools"] = SerializeTools(request.Tools);

        httpRequest.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errBody = await response.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("OpenAI-compatible endpoint returned {StatusCode}: {Body}", (int)response.StatusCode, errBody);
            yield return new CopilotLlmEvent(
                CopilotLlmEventKind.Error,
                Error: $"LLM provider returned HTTP {(int)response.StatusCode}.");
            yield break;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var pendingToolCalls = new Dictionary<int, (string Id, string Name, StringBuilder Args)>();

        while (!reader.EndOfStream)
        {
            ct.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                continue;

            var data = line["data:".Length..].Trim();
            if (data == "[DONE]")
                break;

            JsonDocument? doc = null;
            try
            {
                doc = JsonDocument.Parse(data);
            }
            catch (JsonException)
            {
                continue;
            }

            using (doc)
            {
                if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
                    continue;

                var choice = choices[0];
                if (!choice.TryGetProperty("delta", out var delta))
                    continue;

                if (delta.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String)
                {
                    var text = contentEl.GetString();
                    if (!string.IsNullOrEmpty(text))
                        yield return new CopilotLlmEvent(CopilotLlmEventKind.TextDelta, TextDelta: text);
                }

                if (delta.TryGetProperty("tool_calls", out var tcArray) && tcArray.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tc in tcArray.EnumerateArray())
                    {
                        var idx = tc.TryGetProperty("index", out var idxEl) ? idxEl.GetInt32() : 0;
                        if (!pendingToolCalls.TryGetValue(idx, out var entry))
                            entry = (string.Empty, string.Empty, new StringBuilder());

                        if (tc.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                            entry.Id = idEl.GetString() ?? entry.Id;

                        if (tc.TryGetProperty("function", out var fnEl))
                        {
                            if (fnEl.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                                entry.Name += nameEl.GetString();
                            if (fnEl.TryGetProperty("arguments", out var argsEl) && argsEl.ValueKind == JsonValueKind.String)
                                entry.Args.Append(argsEl.GetString());
                        }

                        pendingToolCalls[idx] = entry;
                    }
                }
            }
        }

        foreach (var (_, call) in pendingToolCalls.OrderBy(kv => kv.Key))
        {
            if (string.IsNullOrWhiteSpace(call.Name))
                continue;
            var id = string.IsNullOrWhiteSpace(call.Id) ? $"call_{Guid.NewGuid():N}" : call.Id;
            var args = call.Args.Length > 0 ? call.Args.ToString() : "{}";
            yield return new CopilotLlmEvent(
                CopilotLlmEventKind.ToolCall,
                ToolCall: new CopilotLlmToolCall(id, call.Name, args));
        }

        yield return new CopilotLlmEvent(CopilotLlmEventKind.Completed);
    }

    private static JsonArray SerializeMessages(IReadOnlyList<CopilotLlmMessage> messages)
    {
        var array = new JsonArray();
        foreach (var msg in messages)
        {
            var obj = new JsonObject
            {
                ["role"] = msg.Role switch
                {
                    CopilotLlmRole.System => "system",
                    CopilotLlmRole.User => "user",
                    CopilotLlmRole.Assistant => "assistant",
                    CopilotLlmRole.Tool => "tool",
                    _ => "user",
                },
            };

            if (msg.Text is not null)
                obj["content"] = msg.Text;
            if (!string.IsNullOrWhiteSpace(msg.ToolCallId))
                obj["tool_call_id"] = msg.ToolCallId;
            if (msg.ToolCalls is { Count: > 0 })
            {
                var calls = new JsonArray();
                foreach (var tc in msg.ToolCalls)
                {
                    calls.Add(new JsonObject
                    {
                        ["id"] = tc.Id,
                        ["type"] = "function",
                        ["function"] = new JsonObject
                        {
                            ["name"] = tc.Name,
                            ["arguments"] = tc.ArgumentsJson,
                        },
                    });
                }
                obj["tool_calls"] = calls;
            }

            array.Add(obj);
        }

        return array;
    }

    private static JsonArray SerializeTools(IReadOnlyList<CopilotLlmToolDescriptor> tools)
    {
        var array = new JsonArray();
        foreach (var tool in tools)
        {
            JsonNode? parameters;
            try
            {
                parameters = JsonNode.Parse(tool.ParametersJsonSchema);
            }
            catch
            {
                parameters = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
            }

            array.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    ["parameters"] = parameters,
                },
            });
        }

        return array;
    }

    private static bool ContainsAny(string haystack, params string[] needles) =>
        needles.Any(n => haystack.Contains(n, StringComparison.OrdinalIgnoreCase));

    private static bool ContainsPersian(string text) =>
        text.Any(c => c is >= '\u0600' and <= '\u06FF');

    private static IEnumerable<string> ChunkText(string text, int chunkSize)
    {
        for (var i = 0; i < text.Length; i += chunkSize)
            yield return text.Substring(i, Math.Min(chunkSize, text.Length - i));
    }
}
