namespace ME.Copilot.Core.Abstractions;

public enum CopilotLlmRole
{
    System,
    User,
    Assistant,
    Tool,
}

public sealed record CopilotLlmToolCall(string Id, string Name, string ArgumentsJson);

public sealed record CopilotLlmToolDescriptor(string Name, string Description, string ParametersJsonSchema);

public sealed record CopilotLlmMessage(
    CopilotLlmRole Role,
    string? Text,
    IReadOnlyList<CopilotLlmToolCall>? ToolCalls = null,
    string? ToolCallId = null,
    string? ToolName = null);

public sealed record CopilotLlmRequest(
    IReadOnlyList<CopilotLlmMessage> Messages,
    IReadOnlyList<CopilotLlmToolDescriptor>? Tools = null,
    string? Model = null,
    double Temperature = 0.2,
    int? MaxTokens = null,
    CopilotPrincipal? Principal = null,
    string? ProjectId = null);

public enum CopilotLlmEventKind
{
    TextDelta,
    ToolCall,
    Usage,
    Completed,
    Error,
}

public sealed record CopilotLlmEvent(
    CopilotLlmEventKind Kind,
    string? TextDelta = null,
    CopilotLlmToolCall? ToolCall = null,
    int? InputTokens = null,
    int? OutputTokens = null,
    string? Error = null);

/// <summary>Provider-agnostic streaming + tool-calling transport implemented by the host.</summary>
public interface ICopilotLlmTransport
{
    IAsyncEnumerable<CopilotLlmEvent> StreamAsync(CopilotLlmRequest request, CancellationToken ct);
}
