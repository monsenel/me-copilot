using ME.Copilot.Core.Abstractions;

namespace ME.Copilot.Demo.Copilot;

/// <summary>Logs Copilot tool executions and action confirmation decisions via <see cref="ILogger"/>.</summary>
public sealed class DemoAuditSink : ICopilotAuditSink
{
    private readonly ILogger<DemoAuditSink> _logger;

    public DemoAuditSink(ILogger<DemoAuditSink> logger) => _logger = logger;

    public Task RecordToolInvocationAsync(CopilotToolAuditEntry entry, CancellationToken ct)
    {
        _logger.LogInformation(
            "Copilot tool {ToolName} invoked by user {UserId} in thread {ThreadId} (Succeeded={Succeeded})",
            entry.ToolName,
            entry.UserId,
            entry.ThreadId,
            entry.Succeeded);
        return Task.CompletedTask;
    }

    public Task RecordActionDecisionAsync(CopilotActionAuditEntry entry, CancellationToken ct)
    {
        _logger.LogInformation(
            "Copilot action {ActionType} ({ActionId}) decision={Decision} succeeded={Succeeded}",
            entry.ActionType,
            entry.PendingActionId,
            entry.Decision,
            entry.Succeeded);
        return Task.CompletedTask;
    }
}
