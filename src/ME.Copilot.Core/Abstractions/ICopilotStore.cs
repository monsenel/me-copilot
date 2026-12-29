using ME.Copilot.Contracts;

namespace ME.Copilot.Core.Abstractions;

public static class CopilotActionStatuses
{
    public const string Pending = "Pending";
    public const string Executing = "Executing";
    public const string Confirmed = "Confirmed";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
    public const string Failed = "Failed";
}

public sealed record CopilotStoredThread(
    Guid Id,
    Guid OrganizationId,
    Guid UserId,
    string? ProjectId,
    string? ProjectName,
    string Title,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    int MessageCount);

public sealed record CopilotStoredThreadDetail(
    CopilotStoredThread Thread,
    IReadOnlyList<CopilotStoredMessage> Messages);

public sealed record CopilotStoredMessage(
    Guid Id,
    Guid ThreadId,
    string Role,
    string Content,
    IReadOnlyList<CopilotVisualBlock> Blocks,
    CopilotPageContext? PageContext,
    DateTime CreatedAtUtc);

public sealed record CopilotPendingActionCreate(
    Guid Id,
    Guid ThreadId,
    Guid OrganizationId,
    Guid UserId,
    string ActionType,
    string Title,
    string ArgumentsJson,
    IReadOnlyList<ActionDetailItem> Details,
    bool TriggeredAfterUntrustedData,
    DateTime ExpiresAtUtc,
    DateTime CreatedAtUtc);

public sealed record CopilotStoredPendingAction(
    Guid Id,
    Guid ThreadId,
    Guid OrganizationId,
    Guid UserId,
    string ActionType,
    string Title,
    string ArgumentsJson,
    IReadOnlyList<ActionDetailItem> Details,
    bool TriggeredAfterUntrustedData,
    string Status,
    DateTime ExpiresAtUtc,
    DateTime CreatedAtUtc,
    DateTime? ResolvedAtUtc,
    string? ResultMessage,
    string? ResultHref);

/// <summary>
/// Persistence seam for Copilot threads, messages, and pending action cards. Every read/write is scoped
/// to the caller's (OrganizationId, UserId); the store must never return another user's data.
/// </summary>
public interface ICopilotStore
{
    Task<CopilotStoredThread> CreateThreadAsync(
        Guid organizationId, Guid userId, string? projectId, string title, DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredThreadDetail?> GetThreadAsync(
        Guid organizationId, Guid userId, Guid threadId, CancellationToken ct);

    Task<CopilotPagedThreadsDto> ListThreadsAsync(
        Guid organizationId, Guid userId, int page, int pageSize, string? search, CancellationToken ct);

    Task<bool> DeleteThreadAsync(
        Guid organizationId, Guid userId, Guid threadId, DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredMessage> AppendMessageAsync(
        Guid organizationId, Guid threadId, string role, string content,
        IReadOnlyList<CopilotVisualBlock>? blocks, CopilotPageContext? pageContext,
        DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredPendingAction> CreatePendingActionAsync(
        CopilotPendingActionCreate create, CancellationToken ct);

    /// <summary>
    /// Atomically transitions a Pending action owned by (organizationId, userId) and not yet expired
    /// to Executing. Returns null when missing, not owned, expired, or already claimed.
    /// </summary>
    Task<CopilotStoredPendingAction?> TryClaimPendingActionAsync(
        Guid organizationId, Guid userId, Guid pendingActionId, DateTime utcNow, CancellationToken ct);

    Task CompletePendingActionAsync(
        Guid pendingActionId, string status, string? resultMessage, string? resultHref,
        DateTime utcNow, CancellationToken ct);

    Task<bool> CancelPendingActionAsync(
        Guid organizationId, Guid userId, Guid pendingActionId, DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredPendingAction?> GetPendingActionAsync(
        Guid organizationId, Guid userId, Guid pendingActionId, CancellationToken ct);
}
