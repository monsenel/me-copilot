using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;
using ME.Copilot.Core.Security;
using Microsoft.Extensions.Logging;

namespace ME.Copilot.Core.Engine;

/// <summary>
/// Host-agnostic Copilot engine: redacts secrets, enforces capability-based tool filtering, runs the
/// bounded LLM tool loop, streams + persists typed visual blocks, and mediates two-phase HITL actions.
/// </summary>
public sealed class CopilotOrchestrator
{
    public const int MaxToolIterations = 5;
    public const int PendingActionTtlMinutes = 10;
    private const int MaxHistoryMessages = 20;
    private const string SafeToolError = "Tool failed due to an internal error.";
    private const string ToolLimitMessage = "I stopped after reaching the tool-call limit for this message.";

    private readonly IReadOnlyList<ICopilotTool> _tools;
    private readonly IReadOnlyList<ICopilotActionExecutor> _actionExecutors;
    private readonly ICopilotLlmTransport _llmTransport;
    private readonly ICopilotPolicy _policy;
    private readonly ICopilotStore _store;
    private readonly ICopilotAuditSink _auditSink;
    private readonly ILogger<CopilotOrchestrator> _logger;

    public CopilotOrchestrator(
        IEnumerable<ICopilotTool> tools,
        IEnumerable<ICopilotActionExecutor> actionExecutors,
        ICopilotLlmTransport llmTransport,
        ICopilotPolicy policy,
        ICopilotStore store,
        ICopilotAuditSink auditSink,
        ILogger<CopilotOrchestrator> logger)
    {
        _tools = tools.ToList();
        _actionExecutors = actionExecutors.ToList();
        _llmTransport = llmTransport;
        _policy = policy;
        _store = store;
        _auditSink = auditSink;
        _logger = logger;
    }

    public async IAsyncEnumerable<CopilotStreamEvent> SendMessageAsync(
        CopilotPrincipal principal,
        Guid? threadId,
        string userText,
        CopilotPageContext context,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var safeText = SecretRedactor.Redact(userText).Trim();
        if (safeText.Length == 0)
        {
            yield return new CopilotStreamEvent(
                CopilotStreamEventKind.Error, Error: "Message cannot be empty.", ThreadId: threadId);
            yield break;
        }

        var decision = await _policy.EvaluateAccessAsync(principal, ct);
        if (!decision.Allowed)
        {
            yield return new CopilotStreamEvent(
                CopilotStreamEventKind.TextDelta,
                TextDelta: decision.DenialMessage ?? "Copilot is not available on the current plan.",
                ThreadId: threadId);
            if (decision.Upsell is not null)
            {
                yield return new CopilotStreamEvent(
                    CopilotStreamEventKind.VisualBlock, VisualBlock: decision.Upsell, ThreadId: threadId);
            }
            yield return new CopilotStreamEvent(CopilotStreamEventKind.Completed, ThreadId: threadId);
            yield break;
        }

        CopilotStoredThreadDetail? existing = null;
        if (threadId.HasValue)
        {
            existing = await _store.GetThreadAsync(principal.TenantId, principal.UserId, threadId.Value, ct);
            if (existing is null)
            {
                yield return new CopilotStreamEvent(
                    CopilotStreamEventKind.Error, Error: "Conversation not found.", ThreadId: threadId);
                yield break;
            }
        }

        var now = DateTime.UtcNow;
        Guid activeThreadId;
        if (existing is null)
        {
            var title = BuildTitle(safeText);
            var created = await _store.CreateThreadAsync(
                principal.TenantId, principal.UserId, context.ProjectId, title, now, ct);
            activeThreadId = created.Id;
            yield return new CopilotStreamEvent(CopilotStreamEventKind.ThreadCreated, ThreadId: activeThreadId);
        }
        else
        {
            activeThreadId = existing.Thread.Id;
        }

        await _store.AppendMessageAsync(
            principal.TenantId, activeThreadId, "user", safeText, null, context, now, ct);

        var allowedTools = _tools
            .Where(t => decision.AllowedCapabilities.Contains(t.RequiredCapability))
            .ToList();
        var excludedToolNames = _tools
            .Where(t => !decision.AllowedCapabilities.Contains(t.RequiredCapability))
            .Select(t => t.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toolDescriptors = allowedTools
            .Select(t => new CopilotLlmToolDescriptor(t.Name, t.Description, t.ParametersJsonSchema))
            .ToList();

        var messages = new List<CopilotLlmMessage>
        {
            new(CopilotLlmRole.System, _policy.BuildSystemPrompt(principal, context, allowedTools, now)),
        };

        if (existing is not null)
        {
            foreach (var previous in existing.Messages.TakeLast(MaxHistoryMessages))
            {
                if (previous.Role == "user")
                    messages.Add(new CopilotLlmMessage(CopilotLlmRole.User, previous.Content));
                else if (previous.Role == "assistant")
                    messages.Add(new CopilotLlmMessage(CopilotLlmRole.Assistant, previous.Content));
            }
        }

        messages.Add(new CopilotLlmMessage(CopilotLlmRole.User, safeText));

        var allBlocks = new List<CopilotVisualBlock>();
        var pendingBlockEvents = new List<CopilotStreamEvent>();
        var emittedLinkBlock = false;
        var seenTableTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenKpiSignatures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenChartKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var assistantText = new StringBuilder();
        var sawUntrustedData = false;
        var upsellEmitted = false;
        var abortedWithError = false;
        var hitToolLimit = false;

        for (var iteration = 0; iteration < MaxToolIterations; iteration++)
        {
            var request = new CopilotLlmRequest(messages.ToList(), toolDescriptors, Principal: principal, ProjectId: context.ProjectId);
            var toolCalls = new List<CopilotLlmToolCall>();

            await foreach (var ev in _llmTransport.StreamAsync(request, ct))
            {
                ct.ThrowIfCancellationRequested();

                if (ev.Kind == CopilotLlmEventKind.TextDelta && !string.IsNullOrEmpty(ev.TextDelta))
                {
                    assistantText.Append(ev.TextDelta);
                    yield return new CopilotStreamEvent(
                        CopilotStreamEventKind.TextDelta, TextDelta: ev.TextDelta, ThreadId: activeThreadId);
                }
                else if (ev.Kind == CopilotLlmEventKind.ToolCall && ev.ToolCall is not null)
                {
                    toolCalls.Add(ev.ToolCall);
                }
                else if (ev.Kind == CopilotLlmEventKind.Error)
                {
                    abortedWithError = true;
                    yield return new CopilotStreamEvent(
                        CopilotStreamEventKind.Error,
                        Error: ev.Error ?? "The model call failed.",
                        ThreadId: activeThreadId);
                    break;
                }
            }

            if (abortedWithError)
                break;

            if (toolCalls.Count == 0)
                break;

            messages.Add(new CopilotLlmMessage(CopilotLlmRole.Assistant, null, toolCalls));

            foreach (var call in toolCalls)
            {
                ct.ThrowIfCancellationRequested();

                var tool = allowedTools.FirstOrDefault(
                    t => string.Equals(t.Name, call.Name, StringComparison.OrdinalIgnoreCase));

                if (tool is null)
                {
                    if (excludedToolNames.Contains(call.Name) && !upsellEmitted && decision.Upsell is not null)
                    {
                        upsellEmitted = true;
                        allBlocks.Add(decision.Upsell);
                        pendingBlockEvents.Add(new CopilotStreamEvent(
                            CopilotStreamEventKind.VisualBlock,
                            VisualBlock: decision.Upsell,
                            ThreadId: activeThreadId));
                    }

                    messages.Add(new CopilotLlmMessage(
                        CopilotLlmRole.Tool,
                        "Tool is not available.",
                        ToolCallId: call.Id,
                        ToolName: call.Name));
                    continue;
                }

                yield return new CopilotStreamEvent(
                    CopilotStreamEventKind.ToolStarted, ToolName: tool.Name, ThreadId: activeThreadId);

                CopilotToolOutput output;
                Exception? toolError = null;
                try
                {
                    var arguments = ParseArguments(call.ArgumentsJson);
                    var toolContext = new CopilotToolContext(principal, activeThreadId, context, sawUntrustedData);
                    output = await tool.ExecuteAsync(toolContext, arguments, ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    toolError = ex;
                    _logger.LogError(ex, "Copilot tool {ToolName} failed.", tool.Name);
                    output = new CopilotToolOutput(SafeToolError);
                }

                var succeeded = toolError is null;
                if (output.ContainsUntrustedData)
                    sawUntrustedData = true;

                var summaryForLlm = output.ContainsUntrustedData
                    ? PromptSafetyWrapper.WrapUntrusted(tool.Name, output.LlmSummary)
                    : SecretRedactor.Redact(output.LlmSummary);

                if (output.VisualBlocks is { Count: > 0 })
                {
                    foreach (var block in output.VisualBlocks)
                    {
                        // Avoid stacking duplicate visual blocks when a turn invokes tools multiple times.
                        if (block is LinkListBlock)
                        {
                            if (emittedLinkBlock)
                                continue;
                            emittedLinkBlock = true;
                        }
                        else if (block is TableBlock tbl && !string.IsNullOrWhiteSpace(tbl.Title))
                        {
                            if (!seenTableTitles.Add(tbl.Title))
                                continue;
                        }
                        else if (block is KpiStripBlock kpi)
                        {
                            var signature = string.Join("|", kpi.Items.Select(i => $"{i.Label}={i.Value}"));
                            if (!seenKpiSignatures.Add(signature))
                                continue;
                        }
                        else if (block is ChartBlock chart && !string.IsNullOrWhiteSpace(chart.Title))
                        {
                            if (!seenChartKeys.Add($"{chart.ChartType}:{chart.Title}"))
                                continue;
                        }

                        allBlocks.Add(block);
                        pendingBlockEvents.Add(new CopilotStreamEvent(
                            CopilotStreamEventKind.VisualBlock, VisualBlock: block, ThreadId: activeThreadId));
                    }
                }

                if (succeeded && output.PendingAction is { } draft)
                {
                    var actionNow = DateTime.UtcNow;
                    var expiresAt = actionNow.AddMinutes(PendingActionTtlMinutes);
                    var pending = await _store.CreatePendingActionAsync(
                        new CopilotPendingActionCreate(
                            Guid.NewGuid(),
                            activeThreadId,
                            principal.TenantId,
                            principal.UserId,
                            draft.ActionType,
                            draft.Title,
                            draft.ArgumentsJson,
                            draft.Details,
                            sawUntrustedData,
                            expiresAt,
                            actionNow),
                        ct);

                    var card = new ActionCardBlock(
                        pending.Id,
                        draft.ActionType,
                        draft.Title,
                        CopilotActionStatus.Pending,
                        pending.ExpiresAtUtc,
                        pending.TriggeredAfterUntrustedData,
                        draft.Details);

                    allBlocks.Add(card);
                    pendingBlockEvents.Add(new CopilotStreamEvent(
                        CopilotStreamEventKind.ActionProposed,
                        VisualBlock: card,
                        ThreadId: activeThreadId));
                }

                await RecordToolAuditAsync(
                    new CopilotToolAuditEntry(
                        principal.TenantId,
                        principal.UserId,
                        activeThreadId,
                        tool.Name,
                        tool.RiskTier,
                        succeeded,
                        output.ContainsUntrustedData,
                        DateTime.UtcNow),
                    ct);

                yield return new CopilotStreamEvent(
                    CopilotStreamEventKind.ToolFinished, ToolName: tool.Name, ThreadId: activeThreadId);

                messages.Add(new CopilotLlmMessage(
                    CopilotLlmRole.Tool,
                    summaryForLlm,
                    ToolCallId: call.Id,
                    ToolName: call.Name));
            }

            if (iteration == MaxToolIterations - 1)
                hitToolLimit = true;
        }

        if (hitToolLimit && assistantText.Length == 0)
        {
            assistantText.Append(ToolLimitMessage);
            yield return new CopilotStreamEvent(
                CopilotStreamEventKind.TextDelta, TextDelta: ToolLimitMessage, ThreadId: activeThreadId);
        }

        // Emit visual blocks & action cards after text streaming completes so blocks appear below the reply without jumping.
        // If this turn produced new visual blocks (e.g. a requested chart), suppress blocks already shown verbatim
        // in the immediately preceding assistant message so data-lookup tools don't repeat the same KPI/table.
        var prevBlocks = existing?.Messages
            .LastOrDefault(m => m.Role == "assistant")
            ?.Blocks;
        if (prevBlocks is { Count: > 0 } && pendingBlockEvents.Count > 0)
        {
            var prevSignatures = prevBlocks
                .Select(VisualBlockSignature)
                .Where(s => s is not null)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var hasNovelBlock = pendingBlockEvents.Any(ev =>
                ev.Kind != CopilotStreamEventKind.VisualBlock
                || ev.VisualBlock is null
                || VisualBlockSignature(ev.VisualBlock) is not { } sig
                || !prevSignatures.Contains(sig));

            if (hasNovelBlock)
            {
                pendingBlockEvents = pendingBlockEvents
                    .Where(ev =>
                        ev.Kind != CopilotStreamEventKind.VisualBlock
                        || ev.VisualBlock is null
                        || VisualBlockSignature(ev.VisualBlock) is not { } sig
                        || !prevSignatures.Contains(sig))
                    .ToList();

                allBlocks = pendingBlockEvents
                    .Where(ev => ev.VisualBlock is not null)
                    .Select(ev => ev.VisualBlock!)
                    .ToList();
            }
        }

        foreach (var blockEvent in pendingBlockEvents)
        {
            ct.ThrowIfCancellationRequested();
            yield return blockEvent;
        }

        // Guarantee the upsell card appears when configured by policy even if no tool emitted it.
        if (decision.Upsell is not null && !allBlocks.OfType<UpsellCardBlock>().Any())
        {
            allBlocks.Add(decision.Upsell);
            yield return new CopilotStreamEvent(
                CopilotStreamEventKind.VisualBlock,
                VisualBlock: decision.Upsell,
                ThreadId: activeThreadId);
        }

        Guid? assistantMessageId = null;
        if (assistantText.Length > 0 || allBlocks.Count > 0)
        {
            var assistantMessage = await _store.AppendMessageAsync(
                principal.TenantId,
                activeThreadId,
                "assistant",
                assistantText.ToString(),
                allBlocks,
                null,
                DateTime.UtcNow,
                ct);
            assistantMessageId = assistantMessage.Id;
        }

        yield return new CopilotStreamEvent(
            CopilotStreamEventKind.Completed,
            ThreadId: activeThreadId,
            MessageId: assistantMessageId);
    }

    public async Task<ConfirmActionResponse> ConfirmActionAsync(
        CopilotPrincipal principal,
        Guid pendingActionId,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var claimed = await _store.TryClaimPendingActionAsync(
            principal.TenantId, principal.UserId, pendingActionId, now, ct);

        if (claimed is null)
        {
            await RecordActionAuditAsync(
                new CopilotActionAuditEntry(
                    principal.TenantId, principal.UserId, pendingActionId, "unknown", "confirm",
                    false, "Action unavailable, expired, or already claimed.", DateTime.UtcNow),
                ct);
            return ConfirmActionResponse.Fail("This action is no longer available or has expired.");
        }

        if (claimed.OrganizationId != principal.TenantId || claimed.UserId != principal.UserId)
        {
            await _store.CompletePendingActionAsync(
                pendingActionId, CopilotActionStatuses.Failed, "Not authorized.", null, DateTime.UtcNow, ct);
            await RecordActionAuditAsync(
                new CopilotActionAuditEntry(
                    principal.TenantId, principal.UserId, pendingActionId, claimed.ActionType, "confirm",
                    false, "Ownership mismatch.", DateTime.UtcNow),
                ct);
            return ConfirmActionResponse.Fail("This action is not available.", CopilotActionStatuses.Failed);
        }

        if (claimed.ExpiresAtUtc <= now)
        {
            await _store.CompletePendingActionAsync(
                pendingActionId, CopilotActionStatuses.Expired, "Action expired.", null, DateTime.UtcNow, ct);
            await RecordActionAuditAsync(
                new CopilotActionAuditEntry(
                    principal.TenantId, principal.UserId, pendingActionId, claimed.ActionType, "confirm",
                    false, "Action expired.", DateTime.UtcNow),
                ct);
            return ConfirmActionResponse.Fail("This action has expired.", CopilotActionStatuses.Expired);
        }

        var executor = _actionExecutors.FirstOrDefault(
            e => string.Equals(e.ActionType, claimed.ActionType, StringComparison.OrdinalIgnoreCase));
        if (executor is null)
        {
            await _store.CompletePendingActionAsync(
                pendingActionId, CopilotActionStatuses.Failed, "No handler registered.", null, DateTime.UtcNow, ct);
            await RecordActionAuditAsync(
                new CopilotActionAuditEntry(
                    principal.TenantId, principal.UserId, pendingActionId, claimed.ActionType, "confirm",
                    false, "No executor registered for action type.", DateTime.UtcNow),
                ct);
            return ConfirmActionResponse.Fail("No handler is registered for this action.", CopilotActionStatuses.Failed);
        }

        var decision = await _policy.EvaluateAccessAsync(principal, ct);
        if (!decision.Allowed || !decision.AllowedCapabilities.Contains(executor.RequiredCapability))
        {
            var denial = decision.DenialMessage
                ?? "This action requires an upgraded plan and editor access.";
            await _store.CompletePendingActionAsync(
                pendingActionId, CopilotActionStatuses.Failed, denial, null, DateTime.UtcNow, ct);
            await RecordActionAuditAsync(
                new CopilotActionAuditEntry(
                    principal.TenantId, principal.UserId, pendingActionId, claimed.ActionType, "confirm",
                    false, "Policy denied confirmation.", DateTime.UtcNow),
                ct);
            return ConfirmActionResponse.Fail(denial, CopilotActionStatuses.Failed);
        }

        ConfirmActionResponse result;
        try
        {
            result = await executor.ExecuteConfirmedAsync(principal, claimed.ArgumentsJson, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Copilot action {ActionType} failed during confirmation.", claimed.ActionType);
            result = ConfirmActionResponse.Fail(
                "Action failed due to an internal error.", CopilotActionStatuses.Failed);
        }

        var status = result.Success ? CopilotActionStatuses.Confirmed : CopilotActionStatuses.Failed;
        await _store.CompletePendingActionAsync(
            pendingActionId, status, result.Message, result.ResultHref, DateTime.UtcNow, ct);

        await RecordActionAuditAsync(
            new CopilotActionAuditEntry(
                principal.TenantId,
                principal.UserId,
                pendingActionId,
                claimed.ActionType,
                "confirm",
                result.Success,
                result.Message,
                DateTime.UtcNow),
            ct);

        return result with { ActionStatus = result.ActionStatus ?? status };
    }

    public async Task<bool> CancelActionAsync(
        CopilotPrincipal principal,
        Guid pendingActionId,
        CancellationToken ct)
    {
        var existing = await _store.GetPendingActionAsync(
            principal.TenantId, principal.UserId, pendingActionId, ct);

        var cancelled = await _store.CancelPendingActionAsync(
            principal.TenantId, principal.UserId, pendingActionId, DateTime.UtcNow, ct);

        await RecordActionAuditAsync(
            new CopilotActionAuditEntry(
                principal.TenantId,
                principal.UserId,
                pendingActionId,
                existing?.ActionType ?? "unknown",
                "cancel",
                cancelled,
                cancelled ? "Cancelled by user." : "Action unavailable or already resolved.",
                DateTime.UtcNow),
            ct);

        return cancelled;
    }

    private static string? VisualBlockSignature(CopilotVisualBlock block) => block switch
    {
        KpiStripBlock kpi => "kpi:" + string.Join("|", kpi.Items.Select(i => $"{i.Label}={i.Value}")),
        TableBlock tbl => "table:" + tbl.Title + "|" + tbl.Rows.Count + "|" +
            string.Join(";", tbl.Rows.Take(5).Select(r => string.Join(",", r.Select(c => c.Text)))),
        ChartBlock chart => $"chart:{chart.ChartType}:{chart.Title}",
        LinkListBlock links => "links:" + string.Join("|", links.Links.Select(l => l.Href)),
        _ => null,
    };

    private async Task RecordToolAuditAsync(CopilotToolAuditEntry entry, CancellationToken ct)
    {
        try
        {
            await _auditSink.RecordToolInvocationAsync(entry, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to record Copilot tool audit entry for {ToolName}.", entry.ToolName);
        }
    }

    private async Task RecordActionAuditAsync(CopilotActionAuditEntry entry, CancellationToken ct)
    {
        try
        {
            await _auditSink.RecordActionDecisionAsync(entry, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to record Copilot action audit entry for {PendingActionId}.", entry.PendingActionId);
        }
    }

    private static string BuildTitle(string safeText)
    {
        var collapsed = string.Join(' ', safeText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= 80 ? collapsed : collapsed[..80];
    }

    private static JsonElement ParseArguments(string? json)
    {
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var parsed = JsonDocument.Parse(json);
                return parsed.RootElement.Clone();
            }
            catch (JsonException)
            {
                // Fall through to an empty object below.
            }
        }

        using var empty = JsonDocument.Parse("{}");
        return empty.RootElement.Clone();
    }
}
