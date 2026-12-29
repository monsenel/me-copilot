using System.Text.Json.Serialization;

namespace ME.Copilot.Contracts;

[JsonConverter(typeof(CamelCaseEnumConverter<CopilotStreamEventKind>))]
public enum CopilotStreamEventKind
{
    ThreadCreated,
    TextDelta,
    ToolStarted,
    ToolFinished,
    VisualBlock,
    ActionProposed,
    Completed,
    Error,
}

/// <summary>One event in the server-to-client Copilot stream.</summary>
public sealed record CopilotStreamEvent(
    CopilotStreamEventKind Kind,
    string? TextDelta = null,
    string? ToolName = null,
    CopilotVisualBlock? VisualBlock = null,
    Guid? ThreadId = null,
    Guid? MessageId = null,
    string? Error = null);
