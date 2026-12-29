namespace ME.Copilot.Contracts;

public sealed record CopilotThreadSummaryDto(
    Guid Id,
    string Title,
    string? ProjectId,
    string? ProjectName,
    int MessageCount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record CopilotThreadDetailDto(
    Guid Id,
    string Title,
    string? ProjectId,
    string? ProjectName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    IReadOnlyList<CopilotMessageDto> Messages);

public sealed record CopilotMessageDto(
    Guid Id,
    Guid ThreadId,
    string Role,
    string Content,
    IReadOnlyList<CopilotVisualBlock> Blocks,
    DateTime CreatedAtUtc);

public sealed record CopilotPendingActionDto(
    Guid Id,
    Guid ThreadId,
    string ActionType,
    string Title,
    string Status,
    bool TriggeredAfterUntrustedData,
    DateTime ExpiresAtUtc,
    DateTime CreatedAtUtc,
    string? ResultMessage = null,
    string? ResultHref = null);

/// <summary>Client request to stream one Copilot turn. Identity is never taken from this payload.</summary>
public sealed record SendCopilotMessageRequest(
    Guid? ThreadId,
    string Text,
    CopilotPageContext? Context = null,
    Guid? OrganizationId = null);

public sealed record ConfirmActionResponse(
    bool Success,
    string Message,
    string? ResultHref = null,
    string? ActionStatus = null)
{
    public static ConfirmActionResponse Ok(string message, string? resultHref = null, string actionStatus = "confirmed") =>
        new(true, message, resultHref, actionStatus);

    public static ConfirmActionResponse Fail(string message, string? actionStatus = null) =>
        new(false, message, null, actionStatus);
}

public sealed record CopilotPagedThreadsDto(
    IReadOnlyList<CopilotThreadSummaryDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
