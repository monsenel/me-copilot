using System.Runtime.CompilerServices;
using System.Security.Claims;
using ME.Copilot.AspNetCore.Abstractions;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Engine;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace ME.Copilot.AspNetCore.Hubs;

/// <summary>Profile-isolated SignalR hub streaming Copilot turns over IAsyncEnumerable.</summary>
[Authorize]
public class CopilotHub<TProfileMarker> : Hub where TProfileMarker : ICopilotProfileMarker
{
    private readonly IServiceProvider _services;

    public CopilotHub(IServiceProvider services) => _services = services;

    public async IAsyncEnumerable<CopilotStreamEvent> StreamChat(
        SendCopilotMessageRequest request,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (request is null)
            throw new HubException("Invalid Copilot request.");

        var profileName = TProfileMarker.ProfileName;
        var resolver = _services.GetRequiredKeyedService<ICopilotPrincipalResolver>(profileName);
        var user = Context.User ?? new ClaimsPrincipal(new ClaimsIdentity());
        var principal = await resolver.ResolveAsync(user, request.OrganizationId, ct);
        if (principal is null)
            throw new HubException("Copilot access denied.");

        var orchestrator = _services.GetRequiredKeyedService<CopilotOrchestrator>(profileName);
        var context = request.Context
            ?? new CopilotPageContext("/", null, null, null, null, "guided", "fa");

        await foreach (var streamEvent in orchestrator
            .SendMessageAsync(principal, request.ThreadId, request.Text ?? string.Empty, context, ct)
            .WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            yield return streamEvent;
        }
    }
}
