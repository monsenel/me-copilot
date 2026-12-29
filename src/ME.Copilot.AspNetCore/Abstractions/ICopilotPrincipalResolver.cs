using System.Security.Claims;
using ME.Copilot.Core.Abstractions;

namespace ME.Copilot.AspNetCore.Abstractions;

/// <summary>Resolves the authenticated Copilot principal from the host's ClaimsPrincipal.</summary>
public interface ICopilotPrincipalResolver
{
    Task<CopilotPrincipal?> ResolveAsync(ClaimsPrincipal user, Guid? requestedOrgId, CancellationToken ct);
}
