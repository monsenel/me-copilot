namespace ME.Copilot.Core.Abstractions;

public sealed record CopilotToolAuditEntry(
    Guid OrganizationId,
    Guid UserId,
    Guid ThreadId,
    string ToolName,
    CopilotToolRiskTier RiskTier,
    bool Succeeded,
    bool ContainsUntrustedData,
    DateTime TimestampUtc);

public sealed record CopilotActionAuditEntry(
    Guid OrganizationId,
    Guid UserId,
    Guid PendingActionId,
    string ActionType,
    string Decision,
    bool Succeeded,
    string? Detail,
    DateTime TimestampUtc);

/// <summary>Host-owned immutable audit sink for tool invocations and action confirm/cancel decisions.</summary>
public interface ICopilotAuditSink
{
    Task RecordToolInvocationAsync(CopilotToolAuditEntry entry, CancellationToken ct);

    Task RecordActionDecisionAsync(CopilotActionAuditEntry entry, CancellationToken ct);
}
