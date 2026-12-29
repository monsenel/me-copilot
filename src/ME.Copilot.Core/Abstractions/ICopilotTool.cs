using System.Text.Json;
using ME.Copilot.Contracts;

namespace ME.Copilot.Core.Abstractions;

/// <summary>Authenticated principal derived strictly from the host's ClaimsPrincipal / ICurrentUser.</summary>
public sealed record CopilotPrincipal(
    Guid UserId,
    Guid TenantId,
    string Role,
    string PlanTier,
    bool IsPatBound);

public enum CopilotToolRiskTier
{
    ReadOnly,
    ConfirmWrite,
}

/// <summary>Per-invocation context handed to a Copilot tool.</summary>
public sealed record CopilotToolContext(
    CopilotPrincipal Principal,
    Guid ThreadId,
    CopilotPageContext PageContext,
    bool SawUntrustedData);

/// <summary>Result of a tool invocation. <see cref="LlmSummary"/> is the only text sent back to the LLM.</summary>
public sealed record CopilotToolOutput(
    string LlmSummary,
    IReadOnlyList<CopilotVisualBlock>? VisualBlocks = null,
    bool ContainsUntrustedData = false,
    CopilotPendingActionDraft? PendingAction = null);

/// <summary>A write tool's proposal — persisted by the orchestrator, never executed in the LLM loop.</summary>
public sealed record CopilotPendingActionDraft(
    string ActionType,
    string Title,
    string ArgumentsJson,
    IReadOnlyList<ActionDetailItem> Details,
    string? SummaryJson = null);

public interface ICopilotTool
{
    string Name { get; }
    string Description { get; }
    string ParametersJsonSchema { get; }
    CopilotToolRiskTier RiskTier { get; }
    string RequiredCapability { get; }

    Task<CopilotToolOutput> ExecuteAsync(CopilotToolContext ctx, JsonElement arguments, CancellationToken ct);
}

/// <summary>Executes a confirmed two-phase action by delegating to the host's existing commands.</summary>
public interface ICopilotActionExecutor
{
    string ActionType { get; }

    string RequiredCapability => CopilotCapabilities.OperateActions;

    Task<ConfirmActionResponse> ExecuteConfirmedAsync(CopilotPrincipal principal, string argumentsJson, CancellationToken ct);
}
