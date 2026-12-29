using ME.Copilot.Contracts;

namespace ME.Copilot.Blazor.Services;

public enum CopilotLayoutMode
{
    Compact,
    Docked,
}

public sealed record CopilotClientOptions
{
    /// <summary>Absolute API base URL (e.g. https://localhost:7299) or "/" for same-origin.</summary>
    public string ApiBaseUrl { get; init; } = "/";

    public string HubPath { get; init; } = "hubs/copilot";

    public string ApiPrefix { get; init; } = "api/copilot";

    /// <summary>Optional host message-handler factory for SignalR (takes the inner handler, returns the wrapped handler — e.g. cookie credentials).</summary>
    public Func<HttpMessageHandler, HttpMessageHandler>? HubHttpMessageHandlerFactory { get; init; }

    /// <summary>Optional host message-handler factory for REST calls when no HttpClient is supplied.</summary>
    public Func<HttpMessageHandler>? ApiHttpMessageHandlerFactory { get; init; }

    /// <summary>Optional host resolver that maps the current page context to a localized display label for the context chip.</summary>
    public Func<CopilotPageContext, string?>? PageLabelResolver { get; init; }

    /// <summary>Optional host resolver that returns route- and language-aware suggested prompts for the empty state.</summary>
    public Func<CopilotPageContext, IReadOnlyList<string>>? SuggestedPromptsResolver { get; init; }

    public int HistoryPageSize { get; init; } = 30;
}

public sealed class CopilotChatMessage
{
    public Guid? Id { get; set; }
    public string Role { get; set; } = "assistant";
    public string Content { get; set; } = string.Empty;
    public List<CopilotVisualBlock> Blocks { get; } = new();
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
