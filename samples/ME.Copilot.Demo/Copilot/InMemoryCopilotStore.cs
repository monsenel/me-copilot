using System.Collections.Concurrent;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;

namespace ME.Copilot.Demo.Copilot;

/// <summary>
/// Thread-safe in-memory <see cref="ICopilotStore"/> for the standalone demo.
/// Scopes every read/write to (OrganizationId, UserId) just like a production DB store.
/// </summary>
public sealed class InMemoryCopilotStore : ICopilotStore
{
    private sealed class ThreadRecord
    {
        public required CopilotStoredThread Metadata { get; set; }
        public List<CopilotStoredMessage> Messages { get; } = [];
        public object SyncRoot { get; } = new();
    }

    private readonly ConcurrentDictionary<Guid, ThreadRecord> _threads = new();
    private readonly ConcurrentDictionary<Guid, CopilotStoredPendingAction> _actions = new();
    private readonly object _actionLock = new();

    public Task<CopilotStoredThread> CreateThreadAsync(
        Guid organizationId,
        Guid userId,
        string? projectId,
        string title,
        DateTime utcNow,
        CancellationToken ct)
    {
        var thread = new CopilotStoredThread(
            Id: Guid.NewGuid(),
            OrganizationId: organizationId,
            UserId: userId,
            ProjectId: projectId,
            ProjectName: "ME Commerce Demo",
            Title: title,
            CreatedAtUtc: utcNow,
            UpdatedAtUtc: utcNow,
            MessageCount: 0);

        _threads[thread.Id] = new ThreadRecord { Metadata = thread };
        return Task.FromResult(thread);
    }

    public Task<CopilotStoredThreadDetail?> GetThreadAsync(
        Guid organizationId,
        Guid userId,
        Guid threadId,
        CancellationToken ct)
    {
        if (!_threads.TryGetValue(threadId, out var record))
            return Task.FromResult<CopilotStoredThreadDetail?>(null);

        lock (record.SyncRoot)
        {
            if (record.Metadata.OrganizationId != organizationId || record.Metadata.UserId != userId)
                return Task.FromResult<CopilotStoredThreadDetail?>(null);

            return Task.FromResult<CopilotStoredThreadDetail?>(
                new CopilotStoredThreadDetail(record.Metadata, record.Messages.ToList()));
        }
    }

    public Task<CopilotPagedThreadsDto> ListThreadsAsync(
        Guid organizationId,
        Guid userId,
        int page,
        int pageSize,
        string? search,
        CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var matching = _threads.Values
            .Select(r =>
            {
                lock (r.SyncRoot)
                    return r.Metadata;
            })
            .Where(t => t.OrganizationId == organizationId && t.UserId == userId)
            .Where(t => string.IsNullOrWhiteSpace(search)
                || t.Title.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(t => t.UpdatedAtUtc)
            .ToList();

        var total = matching.Count;
        var items = matching
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(t => new CopilotThreadSummaryDto(
                t.Id,
                t.Title,
                t.ProjectId,
                t.ProjectName,
                t.MessageCount,
                t.CreatedAtUtc,
                t.UpdatedAtUtc))
            .ToList();

        return Task.FromResult(new CopilotPagedThreadsDto(items, safePage, safeSize, total));
    }

    public Task<bool> DeleteThreadAsync(
        Guid organizationId,
        Guid userId,
        Guid threadId,
        DateTime utcNow,
        CancellationToken ct)
    {
        if (!_threads.TryGetValue(threadId, out var record))
            return Task.FromResult(false);

        lock (record.SyncRoot)
        {
            if (record.Metadata.OrganizationId != organizationId || record.Metadata.UserId != userId)
                return Task.FromResult(false);
        }

        return Task.FromResult(_threads.TryRemove(threadId, out _));
    }

    public Task<CopilotStoredMessage> AppendMessageAsync(
        Guid organizationId,
        Guid threadId,
        string role,
        string content,
        IReadOnlyList<CopilotVisualBlock>? blocks,
        CopilotPageContext? pageContext,
        DateTime utcNow,
        CancellationToken ct)
    {
        if (!_threads.TryGetValue(threadId, out var record))
            throw new InvalidOperationException($"Thread {threadId} does not exist.");

        lock (record.SyncRoot)
        {
            if (record.Metadata.OrganizationId != organizationId)
                throw new UnauthorizedAccessException("Thread does not belong to the caller's organization.");

            var message = new CopilotStoredMessage(
                Id: Guid.NewGuid(),
                ThreadId: threadId,
                Role: role,
                Content: content,
                Blocks: blocks?.ToList() ?? [],
                PageContext: pageContext,
                CreatedAtUtc: utcNow);

            record.Messages.Add(message);
            record.Metadata = record.Metadata with
            {
                UpdatedAtUtc = utcNow,
                MessageCount = record.Messages.Count,
            };

            return Task.FromResult(message);
        }
    }

    public Task<CopilotStoredPendingAction> CreatePendingActionAsync(
        CopilotPendingActionCreate create,
        CancellationToken ct)
    {
        var action = new CopilotStoredPendingAction(
            Id: create.Id,
            ThreadId: create.ThreadId,
            OrganizationId: create.OrganizationId,
            UserId: create.UserId,
            ActionType: create.ActionType,
            Title: create.Title,
            ArgumentsJson: create.ArgumentsJson,
            Details: create.Details,
            TriggeredAfterUntrustedData: create.TriggeredAfterUntrustedData,
            Status: CopilotActionStatuses.Pending,
            ExpiresAtUtc: create.ExpiresAtUtc,
            CreatedAtUtc: create.CreatedAtUtc,
            ResolvedAtUtc: null,
            ResultMessage: null,
            ResultHref: null);

        _actions[action.Id] = action;
        return Task.FromResult(action);
    }

    public Task<CopilotStoredPendingAction?> TryClaimPendingActionAsync(
        Guid organizationId,
        Guid userId,
        Guid pendingActionId,
        DateTime utcNow,
        CancellationToken ct)
    {
        lock (_actionLock)
        {
            if (!_actions.TryGetValue(pendingActionId, out var action))
                return Task.FromResult<CopilotStoredPendingAction?>(null);

            if (action.OrganizationId != organizationId
                || action.UserId != userId
                || !string.Equals(action.Status, CopilotActionStatuses.Pending, StringComparison.OrdinalIgnoreCase)
                || action.ExpiresAtUtc <= utcNow)
            {
                return Task.FromResult<CopilotStoredPendingAction?>(null);
            }

            var claimed = action with { Status = CopilotActionStatuses.Executing };
            _actions[pendingActionId] = claimed;
            return Task.FromResult<CopilotStoredPendingAction?>(claimed);
        }
    }

    public Task CompletePendingActionAsync(
        Guid pendingActionId,
        string status,
        string? resultMessage,
        string? resultHref,
        DateTime utcNow,
        CancellationToken ct)
    {
        lock (_actionLock)
        {
            if (_actions.TryGetValue(pendingActionId, out var action))
            {
                _actions[pendingActionId] = action with
                {
                    Status = status,
                    ResolvedAtUtc = utcNow,
                    ResultMessage = resultMessage,
                    ResultHref = resultHref,
                };
            }
        }

        return Task.CompletedTask;
    }

    public Task<bool> CancelPendingActionAsync(
        Guid organizationId,
        Guid userId,
        Guid pendingActionId,
        DateTime utcNow,
        CancellationToken ct)
    {
        lock (_actionLock)
        {
            if (!_actions.TryGetValue(pendingActionId, out var action))
                return Task.FromResult(false);

            if (action.OrganizationId != organizationId
                || action.UserId != userId
                || !string.Equals(action.Status, CopilotActionStatuses.Pending, StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(false);
            }

            _actions[pendingActionId] = action with
            {
                Status = CopilotActionStatuses.Cancelled,
                ResolvedAtUtc = utcNow,
            };
            return Task.FromResult(true);
        }
    }

    public Task<CopilotStoredPendingAction?> GetPendingActionAsync(
        Guid organizationId,
        Guid userId,
        Guid pendingActionId,
        CancellationToken ct)
    {
        if (!_actions.TryGetValue(pendingActionId, out var action))
            return Task.FromResult<CopilotStoredPendingAction?>(null);

        if (action.OrganizationId != organizationId || action.UserId != userId)
            return Task.FromResult<CopilotStoredPendingAction?>(null);

        return Task.FromResult<CopilotStoredPendingAction?>(action);
    }
}
