using System.Security.Claims;
using ME.Copilot.AspNetCore.Abstractions;
using ME.Copilot.Core.Abstractions;

namespace ME.Copilot.Demo.Copilot;

/// <summary>Resolves the authenticated <see cref="CopilotPrincipal"/> from ASP.NET Core claims.</summary>
public sealed class DemoPrincipalResolver : ICopilotPrincipalResolver
{
    public Task<CopilotPrincipal?> ResolveAsync(ClaimsPrincipal user, Guid? requestedOrgId, CancellationToken ct)
    {
        var userIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var orgIdClaim = user.FindFirstValue("org_id");
        var role = user.FindFirstValue(ClaimTypes.Role) ?? "Owner";

        var userId = Guid.TryParse(userIdClaim, out var parsedUser)
            ? parsedUser
            : DemoAuthenticationHandler.DemoUserId;

        var tenantId = requestedOrgId
            ?? (Guid.TryParse(orgIdClaim, out var parsedOrg) ? parsedOrg : DemoAuthenticationHandler.DemoTenantId);

        var principal = new CopilotPrincipal(
            UserId: userId,
            TenantId: tenantId,
            Role: role,
            PlanTier: "Pro",
            IsPatBound: false);

        return Task.FromResult<CopilotPrincipal?>(principal);
    }
}
