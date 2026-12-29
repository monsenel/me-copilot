using ME.Copilot.AspNetCore.Abstractions;
using ME.Copilot.AspNetCore.Hubs;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;
using ME.Copilot.Core.Engine;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ME.Copilot.AspNetCore.Endpoints;

public static class CopilotEndpointExtensions
{
    public static IEndpointRouteBuilder MapCopilotEndpoints<TProfileMarker>(
        this IEndpointRouteBuilder app,
        string apiPrefix,
        string hubPath,
        string? corsPolicy = null,
        string? authPolicy = null)
        where TProfileMarker : ICopilotProfileMarker
    {
        var profileName = TProfileMarker.ProfileName;
        var group = app.MapGroup(apiPrefix);
        ApplyCorsAndAuth(group, corsPolicy, authPolicy);

        group.MapGet("/threads", async (
            HttpContext http,
            int? page,
            int? pageSize,
            string? search,
            CancellationToken ct) =>
        {
            var principal = await ResolveAsync(http, profileName, ct);
            if (principal is null)
                return Results.Unauthorized();

            var store = http.RequestServices.GetRequiredKeyedService<ICopilotStore>(profileName);
            var result = await store.ListThreadsAsync(
                principal.TenantId, principal.UserId, page ?? 1, pageSize ?? 20, search, ct);
            return Results.Ok(result);
        });

        group.MapGet("/threads/{threadId:guid}", async (
            HttpContext http,
            Guid threadId,
            CancellationToken ct) =>
        {
            var principal = await ResolveAsync(http, profileName, ct);
            if (principal is null)
                return Results.Unauthorized();

            var store = http.RequestServices.GetRequiredKeyedService<ICopilotStore>(profileName);
            var detail = await store.GetThreadAsync(
                principal.TenantId, principal.UserId, threadId, ct);
            return detail is null ? Results.NotFound() : Results.Ok(ToDetail(detail));
        });

        group.MapDelete("/threads/{threadId:guid}", async (
            HttpContext http,
            Guid threadId,
            CancellationToken ct) =>
        {
            var principal = await ResolveAsync(http, profileName, ct);
            if (principal is null)
                return Results.Unauthorized();

            var store = http.RequestServices.GetRequiredKeyedService<ICopilotStore>(profileName);
            var deleted = await store.DeleteThreadAsync(
                principal.TenantId, principal.UserId, threadId, DateTime.UtcNow, ct);
            return deleted ? Results.NoContent() : Results.NotFound();
        });

        group.MapPost("/actions/{actionId:guid}/confirm", async (
            HttpContext http,
            Guid actionId,
            CancellationToken ct) =>
        {
            var principal = await ResolveAsync(http, profileName, ct);
            if (principal is null)
                return Results.Unauthorized();

            var orchestrator = http.RequestServices.GetRequiredKeyedService<CopilotOrchestrator>(profileName);
            var result = await orchestrator.ConfirmActionAsync(principal, actionId, ct);
            return Results.Ok(result);
        });

        group.MapPost("/actions/{actionId:guid}/cancel", async (
            HttpContext http,
            Guid actionId,
            CancellationToken ct) =>
        {
            var principal = await ResolveAsync(http, profileName, ct);
            if (principal is null)
                return Results.Unauthorized();

            var orchestrator = http.RequestServices.GetRequiredKeyedService<CopilotOrchestrator>(profileName);
            var cancelled = await orchestrator.CancelActionAsync(principal, actionId, ct);
            var response = cancelled
                ? ConfirmActionResponse.Ok("Cancelled", null, CopilotActionStatuses.Cancelled)
                : ConfirmActionResponse.Fail("This action is no longer available.");
            return Results.Ok(response);
        });

        var hub = app.MapHub<CopilotHub<TProfileMarker>>(hubPath);
        ApplyCorsAndAuth(hub, corsPolicy, authPolicy);

        return app;
    }

    private static void ApplyCorsAndAuth(
        IEndpointConventionBuilder builder,
        string? corsPolicy,
        string? authPolicy)
    {
        if (!string.IsNullOrWhiteSpace(corsPolicy))
            builder.RequireCors(corsPolicy);

        if (!string.IsNullOrWhiteSpace(authPolicy))
            builder.RequireAuthorization(authPolicy);
        else
            builder.RequireAuthorization();
    }

    public const string OrganizationIdHeader = "X-Organization-Id";

    private static async Task<CopilotPrincipal?> ResolveAsync(
        HttpContext http,
        string profileName,
        CancellationToken ct)
    {
        Guid? requestedOrgId = null;
        if (http.Request.Headers.TryGetValue(OrganizationIdHeader, out var headerValues)
            && Guid.TryParse(headerValues.FirstOrDefault(), out var headerOrg))
        {
            requestedOrgId = headerOrg;
        }
        else if (http.Request.Query.TryGetValue("organizationId", out var queryValues)
            && Guid.TryParse(queryValues.FirstOrDefault(), out var queryOrg))
        {
            requestedOrgId = queryOrg;
        }

        var resolver = http.RequestServices.GetRequiredKeyedService<ICopilotPrincipalResolver>(profileName);
        return await resolver.ResolveAsync(http.User, requestedOrgId, ct);
    }

    private static CopilotThreadDetailDto ToDetail(CopilotStoredThreadDetail detail) =>
        new(
            detail.Thread.Id,
            detail.Thread.Title,
            detail.Thread.ProjectId,
            detail.Thread.ProjectName,
            detail.Thread.CreatedAtUtc,
            detail.Thread.UpdatedAtUtc,
            detail.Messages
                .Select(m => new CopilotMessageDto(
                    m.Id,
                    m.ThreadId,
                    m.Role,
                    m.Content,
                    m.Blocks ?? Array.Empty<CopilotVisualBlock>(),
                    m.CreatedAtUtc))
                .ToList());
}
