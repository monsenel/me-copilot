using ME.Copilot.Contracts;

namespace ME.Copilot.Core.Abstractions;

/// <summary>Capability strings shared by the engine and host profiles.</summary>
public static class CopilotCapabilities
{
    public const string Guide = "copilot.guide";
    public const string ReadAnalytics = "copilot.read_analytics";
    public const string GenerateFixPrompt = "copilot.fix_prompt";
    public const string OperateActions = "copilot.operate_actions";
    public const string OperateTests = "copilot.operate_tests";
}

public sealed record CopilotAccessDecision(
    bool Allowed,
    IReadOnlySet<string> AllowedCapabilities,
    int? QuotaRemaining = null,
    string? DenialMessage = null,
    UpsellCardBlock? Upsell = null);

/// <summary>Host-owned authorization, plan gating, quota, and system prompt composition.</summary>
public interface ICopilotPolicy
{
    Task<CopilotAccessDecision> EvaluateAccessAsync(CopilotPrincipal principal, CancellationToken ct);

    string BuildSystemPrompt(
        CopilotPrincipal principal,
        CopilotPageContext pageContext,
        IReadOnlyList<ICopilotTool> allowedTools,
        DateTime utcNow);
}
