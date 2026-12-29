# ME.Copilot Integration Guide

This guide explains how to integrate **ME.Copilot** into any **ASP.NET Core (.NET 10) + Blazor** application (or any custom frontend communicating over HTTP + SignalR). It is structured for both **human developers** and **AI coding agents** performing automated integration.

> **Working Reference Implementation:** See [`samples/ME.Copilot.Demo`](../samples/ME.Copilot.Demo) for a complete, minimal single-process integration (`DemoCopilotProfile`, `InMemoryCopilotStore`, `DemoPrincipalResolver`, `DemoCopilotPolicy`, `DemoAuditSink`, `DemoLlmTransport`, and 5 domain `ICopilotTool` implementations including `render_chart`) runnable via `dotnet run --project samples/ME.Copilot.Demo`.

---

## 1. Architecture Overview

ME.Copilot is split into four libraries with strict inward dependencies:

| Project | Namespace Root | Dependencies | Purpose |
| :--- | :--- | :--- | :--- |
| **`ME.Copilot.Contracts`** | `ME.Copilot.Contracts` | None (pure .NET 10) | Shared wire DTOs (`SendCopilotMessageRequest`, `CopilotPageContext`, `CopilotThreadSummaryDto`, `CopilotThreadDetailDto`, `CopilotPagedThreadsDto`, `ConfirmActionResponse`), streaming events (`CopilotStreamEvent`, `CopilotStreamEventKind`), and polymorphic visual blocks (`CopilotVisualBlock` hierarchy). |
| **`ME.Copilot.Core`** | `ME.Copilot.Core.*` | `ME.Copilot.Contracts`, `Microsoft.Extensions.Logging.Abstractions` (`10.0.16`) | Host-agnostic engine (`CopilotOrchestrator`), host seams (`ICopilotStore`, `ICopilotLlmTransport`, `ICopilotPolicy`, `ICopilotTool`, `ICopilotActionExecutor`, `ICopilotAuditSink`), security utilities (`SecretRedactor`, `PromptSafetyWrapper`), and `JalaliDateRangeParser`. |
| **`ME.Copilot.AspNetCore`** | `ME.Copilot.AspNetCore.*` | `ME.Copilot.Core`, `ME.Copilot.Contracts`, `Microsoft.AspNetCore.App` | Profile-isolated keyed DI (`AddCopilotProfile`, `ICopilotProfileMarker`, `CopilotProfileRegistry`), `ICopilotPrincipalResolver`, Minimal API endpoints (`MapCopilotEndpoints<TProfileMarker>`), and SignalR hub (`CopilotHub<TProfileMarker>`). |
| **`ME.Copilot.Blazor`** | `ME.Copilot.Blazor.*` | `ME.Copilot.Contracts`, `Microsoft.AspNetCore.Components.Web` (`10.0.16`), `Microsoft.AspNetCore.SignalR.Client` (`10.0.16`) | Razor Class Library providing `CopilotShell`, visual block components, `CopilotClientState`, `CopilotClientOptions`, `CopilotStrings`, `CopilotMarkdownRenderer`, and static web assets (`copilot.css`, `copilot.js`). |

### Data Flow

```text
Blazor (CopilotShell + CopilotClientState)
  │
  ├── SignalR: Hub<TProfileMarker>.StreamChat(SendCopilotMessageRequest)
  │     └── ICopilotPrincipalResolver ──► CopilotOrchestrator.SendMessageAsync(...)
  │           ├── SecretRedactor.Redact(userText)
  │           ├── ICopilotPolicy.EvaluateAccessAsync(principal)
  │           ├── ICopilotStore (load/create thread, persist user message)
  │           ├── Bounded tool loop (max 5 iterations):
  │           │     ├── ICopilotLlmTransport.StreamAsync(request)
  │           │     ├── ICopilotTool.ExecuteAsync(ctx, args)
  │           │     ├── PromptSafetyWrapper / SecretRedactor on tool summary
  │           │     ├── Collect & deduplicate VisualBlock / ActionProposed events
  │           │     └── ICopilotAuditSink.RecordToolInvocationAsync(...)
  │           ├── Emit deferred VisualBlock events after assistant text completes
  │           └── ICopilotStore.AppendMessageAsync(assistant text + blocks)
  │
  └── REST: {apiPrefix}/threads, /threads/{id}, /actions/{id}/confirm|cancel
        └── ICopilotPrincipalResolver ──► ICopilotStore / CopilotOrchestrator
```

---

## 2. Step-by-Step Backend Integration

Add project references to your ASP.NET Core host project:

- `ME.Copilot.Contracts`
- `ME.Copilot.Core`
- `ME.Copilot.AspNetCore`

### Step 2.1: Define a Profile Marker

Profiles isolate multiple Copilots (e.g., `"tenant"` vs `"admin"`) in .NET 10 keyed DI so tools, policies, stores, and hubs never leak across surfaces.

```csharp
using ME.Copilot.AspNetCore;

namespace MyApp.Api.Copilot;

public sealed class AppCopilotProfile : ICopilotProfileMarker
{
    public const string Name = "app";
    public static string ProfileName => Name;
}
```

### Step 2.2: Implement the 6 Required Host Abstractions

Every profile registered via `AddCopilotProfile` requires these six services (plus `ICopilotTool` and optionally `ICopilotActionExecutor` implementations):

#### 1. `ICopilotPrincipalResolver` (`ME.Copilot.AspNetCore.Abstractions`)

Resolves the authenticated `CopilotPrincipal` **strictly from `ClaimsPrincipal`** — never trust user/tenant IDs sent in request bodies without verifying membership.

```csharp
public interface ICopilotPrincipalResolver
{
    Task<CopilotPrincipal?> ResolveAsync(ClaimsPrincipal user, Guid? requestedOrgId, CancellationToken ct);
}
```

Return `null` if unauthenticated or unauthorized for `requestedOrgId` (endpoints return `401 Unauthorized`; `CopilotHub` throws `HubException("Copilot access denied.")`).

```csharp
public sealed record CopilotPrincipal(
    Guid UserId,
    Guid TenantId,
    string Role,
    string PlanTier,
    bool IsPatBound);
```

> **Note:** On REST endpoints, `requestedOrgId` is automatically extracted from the `X-Organization-Id` request header (constant `CopilotEndpointExtensions.OrganizationIdHeader`) or the `?organizationId=` query parameter. On SignalR, it comes from `SendCopilotMessageRequest.OrganizationId`.

#### 2. `ICopilotPolicy` (`ME.Copilot.Core.Abstractions`)

Controls access, capability sets, quotas, optional upsell cards, and system prompt composition.

```csharp
public interface ICopilotPolicy
{
    Task<CopilotAccessDecision> EvaluateAccessAsync(CopilotPrincipal principal, CancellationToken ct);

    string BuildSystemPrompt(
        CopilotPrincipal principal,
        CopilotPageContext pageContext,
        IReadOnlyList<ICopilotTool> allowedTools,
        DateTime utcNow);
}
```

- `CopilotAccessDecision(bool Allowed, IReadOnlySet<string> AllowedCapabilities, int? QuotaRemaining = null, string? DenialMessage = null, UpsellCardBlock? Upsell = null)`
- Built-in capability constants in `CopilotCapabilities`:
  - `CopilotCapabilities.Guide` (`"copilot.guide"`)
  - `CopilotCapabilities.ReadAnalytics` (`"copilot.read_analytics"`)
  - `CopilotCapabilities.GenerateFixPrompt` (`"copilot.fix_prompt"`)
  - `CopilotCapabilities.OperateActions` (`"copilot.operate_actions"`) — default capability required by `ICopilotActionExecutor.RequiredCapability` when confirming pending write actions.
  - `CopilotCapabilities.OperateTests` (`"copilot.operate_tests"`)
- `CopilotOrchestrator.ConfirmActionAsync` checks `decision.AllowedCapabilities.Contains(executor.RequiredCapability)`. You may define custom capability strings for both read-only tools and action executors as long as `EvaluateAccessAsync` returns them in `AllowedCapabilities` and your tools/executors declare the matching `RequiredCapability`.

#### 3. `ICopilotStore` (`ME.Copilot.Core.Abstractions`)

Persists threads, messages (with serialized `IReadOnlyList<CopilotVisualBlock>`), and pending actions. **Every query and mutation must filter by `(organizationId, userId)`.**

```csharp
public interface ICopilotStore
{
    Task<CopilotStoredThread> CreateThreadAsync(
        Guid organizationId, Guid userId, string? projectId, string title, DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredThreadDetail?> GetThreadAsync(
        Guid organizationId, Guid userId, Guid threadId, CancellationToken ct);

    Task<CopilotPagedThreadsDto> ListThreadsAsync(
        Guid organizationId, Guid userId, int page, int pageSize, string? search, CancellationToken ct);

    Task<bool> DeleteThreadAsync(
        Guid organizationId, Guid userId, Guid threadId, DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredMessage> AppendMessageAsync(
        Guid organizationId, Guid threadId, string role, string content,
        IReadOnlyList<CopilotVisualBlock>? blocks, CopilotPageContext? pageContext,
        DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredPendingAction> CreatePendingActionAsync(
        CopilotPendingActionCreate create, CancellationToken ct);

    Task<CopilotStoredPendingAction?> TryClaimPendingActionAsync(
        Guid organizationId, Guid userId, Guid pendingActionId, DateTime utcNow, CancellationToken ct);

    Task CompletePendingActionAsync(
        Guid pendingActionId, string status, string? resultMessage, string? resultHref,
        DateTime utcNow, CancellationToken ct);

    Task<bool> CancelPendingActionAsync(
        Guid organizationId, Guid userId, Guid pendingActionId, DateTime utcNow, CancellationToken ct);

    Task<CopilotStoredPendingAction?> GetPendingActionAsync(
        Guid organizationId, Guid userId, Guid pendingActionId, CancellationToken ct);
}
```

> **Atomicity requirement:** `TryClaimPendingActionAsync` must atomically transition a `Pending` action owned by `(organizationId, userId)` with `ExpiresAtUtc > utcNow` to `CopilotActionStatuses.Executing` (e.g., via conditional SQL `UPDATE` or a lock/atomic compare-exchange) and return `null` if already claimed, expired, or not owned.
>
> **Serialization note:** `CopilotVisualBlock` uses `[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]` with `System.Text.Json`. Serialize/deserialize `IReadOnlyList<CopilotVisualBlock>` directly with `JsonSerializer` using `JsonSerializerDefaults.Web`.

#### 4. `ICopilotLlmTransport` (`ME.Copilot.Core.Abstractions`)

Provider-agnostic streaming transport (OpenAI, Azure OpenAI, Anthropic, Gemini, OpenRouter, or a local/mock router).

```csharp
public interface ICopilotLlmTransport
{
    IAsyncEnumerable<CopilotLlmEvent> StreamAsync(CopilotLlmRequest request, CancellationToken ct);
}
```

Yield `CopilotLlmEvent` items:
- `CopilotLlmEventKind.TextDelta` with `TextDelta` as tokens arrive
- `CopilotLlmEventKind.ToolCall` with `ToolCall = new CopilotLlmToolCall(id, name, argumentsJson)`
- `CopilotLlmEventKind.Usage` (optional) with `InputTokens` / `OutputTokens`
- `CopilotLlmEventKind.Error` with `Error` message on failure
- `CopilotLlmEventKind.Completed` at end of turn

#### 5. `ICopilotAuditSink` (`ME.Copilot.Core.Abstractions`)

Records tool invocations and confirm/cancel decisions. Exceptions thrown by the sink are caught and logged by the orchestrator so auditing never breaks a user turn.

```csharp
public interface ICopilotAuditSink
{
    Task RecordToolInvocationAsync(CopilotToolAuditEntry entry, CancellationToken ct);
    Task RecordActionDecisionAsync(CopilotActionAuditEntry entry, CancellationToken ct);
}
```

#### 6. `ICopilotTool` (and optional `ICopilotActionExecutor`) (`ME.Copilot.Core.Abstractions`)

See [Section 4: Tool Authoring Guide](#4-tool-authoring-guide).

---

### Step 2.3: Register the Profile in DI (`Program.cs`)

Ensure SignalR and authentication/authorization are registered, then register your Copilot profile via `AddCopilotProfile`:

```csharp
using ME.Copilot.AspNetCore;
using ME.Copilot.AspNetCore.Endpoints;

builder.Services.AddSignalR();

builder.Services.AddCopilotProfile(AppCopilotProfile.Name, profile => profile
    .UsePolicy<MyCopilotPolicy>()
    .UseStore<MyCopilotStore>()
    .UseLlmTransport<MyLlmTransport>()
    .UseAuditSink<MyCopilotAuditSink>()
    .UsePrincipalResolver<MyPrincipalResolver>()
    .AddTool<DashboardSummaryTool>()
    .AddTool<SearchOrdersTool>()
    .AddTool<TriggerSyncTool>()
    .AddActionExecutor<TriggerSyncActionExecutor>());
```

> **Lifetime rules:** Generic overloads (`UseStore<T>()`, `AddTool<T>()`, etc.) register **keyed scoped** services instantiated via `ActivatorUtilities.CreateInstance`, so constructor injection of `DbContext`, `HttpClient`, `ILogger`, etc. works automatically. Instance overloads (`UseStore(instance)`, `AddTool(instance)`) register **keyed singletons**.

### Step 2.4: Map Endpoints & SignalR Hub (`Program.cs`)

Call `MapCopilotEndpoints<TProfileMarker>` after `UseAuthentication()` and `UseAuthorization()` (and `UseCors()` if cross-origin):

```csharp
app.MapCopilotEndpoints<AppCopilotProfile>(
    apiPrefix: "/api/copilot",
    hubPath: "/hubs/copilot",
    corsPolicy: null,   // optional CORS policy name
    authPolicy: null);  // optional authorization policy name (defaults to RequireAuthorization())
```

This maps:

| Method / Transport | Route | Behavior |
| :--- | :--- | :--- |
| `GET` | `{apiPrefix}/threads?page=1&pageSize=20&search=` | Returns `CopilotPagedThreadsDto` for caller's `(TenantId, UserId)`. |
| `GET` | `{apiPrefix}/threads/{threadId:guid}` | Returns `CopilotThreadDetailDto` (or `404`). |
| `DELETE` | `{apiPrefix}/threads/{threadId:guid}` | Deletes thread (returns `204` or `404`). |
| `POST` | `{apiPrefix}/actions/{actionId:guid}/confirm` | Confirms & executes pending action; returns `ConfirmActionResponse`. |
| `POST` | `{apiPrefix}/actions/{actionId:guid}/cancel` | Cancels pending action; returns `ConfirmActionResponse`. |
| **SignalR Hub** | `{hubPath}` (`CopilotHub<TProfileMarker>`) | Hub method `StreamChat(SendCopilotMessageRequest request, CancellationToken ct)` returning `IAsyncEnumerable<CopilotStreamEvent>`. |

> **Important:** `CopilotHub<TProfileMarker>` is decorated with `[Authorize]`, and `MapCopilotEndpoints` applies `.RequireAuthorization()` by default. If your app has an unauthenticated demo/public mode, you must either provide a custom authentication handler that authenticates a default principal or supply an explicit `authPolicy` that satisfies `[Authorize]`.

### Multi-Tenant & Multi-Profile Isolation

You can register multiple independent profiles in the same ASP.NET Core host (e.g., `TenantCopilotProfile` and `AdminCopilotProfile`):

```csharp
builder.Services.AddCopilotProfile(TenantCopilotProfile.Name, p => ...);
builder.Services.AddCopilotProfile(AdminCopilotProfile.Name, p => ...);

app.MapCopilotEndpoints<TenantCopilotProfile>("/api/copilot", "/hubs/copilot", authPolicy: "TenantUser");
app.MapCopilotEndpoints<AdminCopilotProfile>("/api/admin/copilot", "/hubs/admin-copilot", authPolicy: "PlatformAdmin");
```

Each profile's tools, policy, store, LLM transport, principal resolver, and orchestrator are stored under separate .NET 10 DI keys via `CopilotProfileRegistry`.

---

## 3. Step-by-Step Frontend Integration (Blazor)

Add project references to your Blazor client/web project:

- `ME.Copilot.Contracts`
- `ME.Copilot.Blazor`

### Step 3.1: Include Static Web Assets

Link the stylesheet in `wwwroot/index.html` (Blazor WASM) or `Components/App.razor` (Blazor Web App):

```html
<link rel="stylesheet" href="_content/ME.Copilot.Blazor/copilot.css" />
```

> **JavaScript module:** `_content/ME.Copilot.Blazor/copilot.js` is an ES module imported automatically on demand by `CopilotClientState` via `IJSRuntime`. You do **not** need to add a `<script>` tag for it.

### Step 3.2: Register `CopilotClientState` in DI

Register `CopilotClientState` as a **scoped** service with `CopilotClientOptions`:

```csharp
using ME.Copilot.Blazor.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

builder.Services.AddScoped<CopilotClientState>(sp => new CopilotClientState(
    sp.GetRequiredService<IJSRuntime>(),
    sp.GetRequiredService<NavigationManager>(),
    new CopilotClientOptions
    {
        ApiBaseUrl = "/",            // Absolute API URL (e.g. "https://api.example.com") or "/" for same-origin
        HubPath = "hubs/copilot",    // Matches hubPath in MapCopilotEndpoints
        ApiPrefix = "api/copilot",   // Matches apiPrefix in MapCopilotEndpoints
        HistoryPageSize = 30,
        // Optional: localize the context chip label and empty-state suggested prompts per route/language:
        // PageLabelResolver = ctx => ctx.Route switch { "/orders" => "Orders", _ => "Dashboard" },
        // SuggestedPromptsResolver = ctx => ["Summarize this page", "Show recent orders"],
        // Optional: attach auth/cookie handlers for cross-origin or BFF cookie auth:
        // HubHttpMessageHandlerFactory = inner => new CookieHandler { InnerHandler = inner },
        // ApiHttpMessageHandlerFactory = () => new CookieHandler { InnerHandler = new HttpClientHandler() },
    },
    httpClient: sp.GetRequiredService<IHttpClientFactory>().CreateClient("copilot"))); // optional
```

> **Tip:** If you do not need a custom `HttpClient`, you can also register `CopilotClientOptions` as a singleton (`builder.Services.AddSingleton(new CopilotClientOptions { ... })`) and call `builder.Services.AddScoped<CopilotClientState>()` — see [`samples/ME.Copilot.Demo/Program.cs`](../samples/ME.Copilot.Demo/Program.cs) for a full bilingual EN/FA example of `PageLabelResolver` and `SuggestedPromptsResolver`.
>
> **Blazor Server / InteractiveServer note:** When hosting Blazor InteractiveServer in the same ASP.NET Core app, `NavigationManager.BaseUri` resolves to the live server address. Passing `ApiBaseUrl = "/"` resolves both REST calls and the SignalR hub URL cleanly against `NavigationManager.BaseUri`.

### Step 3.3: Mount `<CopilotShell>` in Your Layout

Add `@using ME.Copilot.Blazor.Components` and `@using ME.Copilot.Blazor.Services` to `_Imports.razor`, then render `<CopilotShell>` in `MainLayout.razor`:

```razor
@inject CopilotClientState CopilotState
@inject NavigationManager Nav

<CopilotShell State="CopilotState"
              Strings="@CopilotStrings.English"
              ShortcutHint="Ctrl+K"
              OnNavigate="href => Nav.NavigateTo(href)"
              OnUpgradeRequested="@(() => Nav.NavigateTo("/billing"))" />
```

**`CopilotShell` parameters:**
- `State` (`CopilotClientState`, required)
- `Strings` (`CopilotStrings`, default `CopilotStrings.English`; built-in host-agnostic `CopilotStrings.Persian` is also provided, or instantiate `new CopilotStrings { ... }` from your `.resx` resources to customize copy such as `PageDefault`, `DefaultSuggestedPrompts`, and upsell text)
- `ShortcutHint` (`string?`, optional tooltip hint shown on the FAB button)
- `OnNavigate` (`EventCallback<string>`, invoked when a user clicks a link inside a `LinkListBlock`, `TableBlock`, or `ActionCardBlock`)
- `OnUpgradeRequested` (`EventCallback`, invoked when a user clicks the CTA button on an `UpsellCardBlock`)

**Layout persistence & context resolution:**
- On first render, `CopilotShell` calls `State.InitializeAsync()` to restore the user's persisted `docked` or `compact` layout preference from browser storage.
- **Context chip label** (`State.GetPageLabel(Strings)`): uses `CopilotClientOptions.PageLabelResolver` if configured, otherwise falls back to `PageContext.Extra["PageTitle"]`, then the capitalized last route segment, and finally `Strings.PageDefault`.
- **Suggested prompts** (`State.GetSuggestedPrompts(Strings)`): uses `CopilotClientOptions.SuggestedPromptsResolver` if configured and non-empty, otherwise falls back to `Strings.DefaultSuggestedPrompts`.

### Step 3.4: Update `CopilotPageContext` Per Page

Call `CopilotState.UpdatePageContext(...)` whenever the route, active entity, tenant, or language changes — either inside each page's `OnParametersSet` or via a centralized `NavigationManager.LocationChanged` tracker service:

```csharp
CopilotState.UpdatePageContext(
    new CopilotPageContext(
        Route: "/orders/1042",
        ProjectId: "store-main",
        ProjectName: "Main Store",
        EntityType: "order",
        EntityId: "1042",
        WorkspaceMode: "default",
        Language: "en",
        Extra: new Dictionary<string, string> { ["status"] = "pending" }),
    planTier: "Pro",
    organizationId: currentTenantId);
```

When `organizationId` changes, `CopilotClientState` automatically cancels any in-flight stream and clears the active thread/history cache to prevent cross-tenant UI bleed.

### Step 3.5: RTL/LTR & Theming CSS Variables

`copilot.css` uses CSS logical properties (`inset-inline-end`, `inline-size`, `border-inline-start`, etc.) so it adapts automatically to `<html dir="rtl">` and `<html dir="ltr">`, including drag-to-resize on the docked panel.

Override any `--copilot-*` custom properties in your host stylesheet (light or dark mode):

| CSS Custom Property | Default (Light) | Purpose |
| :--- | :--- | :--- |
| `--copilot-bg` | `#ffffff` | Shell panel background |
| `--copilot-text` | `#111827` | Primary text color |
| `--copilot-dim` | `#6b7280` | Secondary/muted text color |
| `--copilot-faint` | `#9ca3af` | Placeholder & subtle metadata text |
| `--copilot-surface` | `rgba(15, 23, 42, 0.03)` | Card / message surface fill |
| `--copilot-surface-elevated` | `rgba(15, 23, 42, 0.06)` | Hover / elevated surface fill |
| `--copilot-border` | `rgba(15, 23, 42, 0.12)` | Primary border color |
| `--copilot-border-soft` | `rgba(15, 23, 42, 0.08)` | Subtle divider color |
| `--copilot-shadow` | `0 18px 48px rgba(15, 23, 42, 0.22)` | Panel & FAB shadow |
| `--copilot-accent` | `#10b981` | Brand accent (buttons, focus rings, active states) |
| `--copilot-accent-ink` | `#04130f` | Text/icon color on accent backgrounds |
| `--copilot-accent-soft` | `rgba(16, 185, 129, 0.14)` | Soft accent tint |
| `--copilot-accent-ring` | `rgba(16, 185, 129, 0.38)` | Focus/highlight ring |
| `--copilot-fab-icon` | `#ffffff` | Floating action button icon color |
| `--copilot-icon-bright` | `#34d399` | Highlighted icon color |
| `--copilot-pass` / `--copilot-pass-soft` | `#10b981` / `rgba(16, 185, 129, 0.14)` | Positive/success tone |
| `--copilot-warn` / `--copilot-warn-soft` | `#f59e0b` / `rgba(245, 158, 11, 0.14)` | Warning tone |
| `--copilot-fail` / `--copilot-fail-soft` | `#ef4444` / `rgba(239, 68, 68, 0.12)` | Error/failure tone |
| `--copilot-info` / `--copilot-info-soft` | `#38bdf8` / `rgba(56, 189, 248, 0.14)` | Informational tone |
| `--copilot-docked-w` | `clamp(390px, 34vw, 520px)` | Docked panel width (persisted by `copilot.js` on drag-resize) |

### Non-Blazor Frontends (React / Vue / Angular / Mobile)

Any client that speaks HTTP + SignalR can consume `ME.Copilot.AspNetCore` directly:
1. Connect a SignalR client (`@microsoft/signalr`) to `{hubPath}` with credentials/bearer token.
2. Call `connection.stream("StreamChat", { threadId, text, context, organizationId })` and handle `CopilotStreamEvent` objects (`kind`: `"threadCreated"`, `"textDelta"`, `"toolStarted"`, `"toolFinished"`, `"visualBlock"`, `"actionProposed"`, `"completed"`, `"error"`).
3. Use the REST endpoints (`GET/DELETE {apiPrefix}/threads`, `POST {apiPrefix}/actions/{id}/confirm|cancel`) with the `X-Organization-Id` header when multi-tenant.

---

## 4. Tool Authoring Guide

Tools expose domain queries and actions to the LLM. Implement `ICopilotTool` and register it with `.AddTool<T>()`.

### Read-Only Tool Example (with Visual Blocks)

```csharp
using System.Text.Json;
using ME.Copilot.Contracts;
using ME.Copilot.Core.Abstractions;

public sealed class GetSalesSummaryTool : ICopilotTool
{
    public string Name => "get_sales_summary";
    public string Description => "Returns revenue KPIs, recent orders table, and daily revenue chart.";
    public string ParametersJsonSchema => """
        {
          "type": "object",
          "properties": {
            "days": { "type": "integer", "description": "Lookback window in days (default 7)." }
          }
        }
        """;
    public CopilotToolRiskTier RiskTier => CopilotToolRiskTier.ReadOnly;
    public string RequiredCapability => CopilotCapabilities.ReadAnalytics;

    public async Task<CopilotToolOutput> ExecuteAsync(
        CopilotToolContext ctx, JsonElement arguments, CancellationToken ct)
    {
        var days = arguments.TryGetProperty("days", out var d) && d.TryGetInt32(out var v) ? v : 7;

        // Always scope domain queries to ctx.Principal.TenantId!
        var kpis = new KpiStripBlock(
        [
            new KpiItem("Revenue", "$48,200", Tone: "pass", Delta: "+12%"),
            new KpiItem("Orders", "314", Tone: "info", Delta: "+8%"),
            new KpiItem("Refunds", "2", Tone: "warn"),
        ]);

        var chart = new ChartBlock(
            CopilotChartType.Line,
            Title: $"Daily Revenue ({days}d)",
            Subtitle: "USD",
            Series:
            [
                new ChartSeries("Revenue", "accent",
                [
                    new ChartPoint("Mon", 6200),
                    new ChartPoint("Tue", 7400),
                    new ChartPoint("Wed", 6900),
                ]),
            ]);

        var table = new TableBlock(
            Title: "Top Orders",
            Columns: ["Order", "Customer", "Total", "Status"],
            Rows:
            [
                [
                    new TableCell("#1042", IsMonospace: true, Href: "/orders/1042"),
                    new TableCell("Acme Corp"),
                    new TableCell("$1,250", IsMonospace: true),
                    new TableCell("Paid", Tone: "pass"),
                ],
            ]);

        return new CopilotToolOutput(
            LlmSummary: $"Last {days} days: $48,200 revenue across 314 orders (2 refunds).",
            VisualBlocks: [kpis, chart, table],
            ContainsUntrustedData: false);
    }
}
```

### Visual Blocks Catalog

All visual blocks inherit from `CopilotVisualBlock` (`ME.Copilot.Contracts`). The LLM never generates HTML; your tools construct these typed records and `CopilotMessageView` renders them:

| Block Record | Wire `kind` | Key Properties |
| :--- | :--- | :--- |
| `KpiStripBlock` | `kpi_strip` | `IReadOnlyList<KpiItem>` (`Label`, `Value`, `Tone`: `"neutral"\|"pass"\|"warn"\|"fail"\|"info"`, `Delta?`) |
| `TableBlock` | `table` | `Title`, `Columns`, `Rows` of `TableCell(Text, Tone?, IsMonospace, Href?)` |
| `ChartBlock` | `chart` | `ChartType` (`Line`, `Bar`, `Donut` with multi-color slices), `Title`, `Subtitle?`, `Series` of `ChartSeries(Name, Tone, Points)` |
| `ActionCardBlock` | `action_card` | Created automatically by `CopilotOrchestrator` from `CopilotToolOutput.PendingAction` |
| `FileDownloadBlock` | `file_download` | `FileName`, `MimeType`, `Title`, `PreviewText`, `Content`, `SizeBytes` (use `PromptSafetyWrapper.SanitizeFileName`) |
| `LinkListBlock` | `link_list` | `Title?`, `IReadOnlyList<CopilotLinkItem>(Label, Href)` |
| `UpsellCardBlock` | `upsell_card` | `Title`, `Description`, `RequiredTier`, `CtaLabel` |

For Markdown text responses, `CopilotMessageView` renders assistant `Content` using `CopilotMarkdownRenderer.Render(...)` (supports headings, bold/italic/code, code blocks with copy button, lists, blockquotes, GFM pipe tables, and safe relative `/…` or `https://` links).

> **Streaming & deduplication behavior:** `CopilotOrchestrator` deduplicates identical visual blocks both within a turn and across consecutive follow-up turns when new blocks are produced, and defers emitting `VisualBlock` events until assistant text streaming completes to prevent layout jumps.

### Two-Phase Write Tools (HITL Confirmation)

Write tools **never** mutate state inside `ICopilotTool.ExecuteAsync`. Instead:
1. Return a `CopilotPendingActionDraft` in `CopilotToolOutput.PendingAction` with `RiskTier => CopilotToolRiskTier.ConfirmWrite` and `RequiredCapability => CopilotCapabilities.OperateActions` (or a custom capability string).
2. `CopilotOrchestrator` persists the pending action (10-minute TTL) and emits an `ActionCardBlock`.
3. When the user clicks **Confirm & run**, `CopilotOrchestrator.ConfirmActionAsync` atomically claims the action, resolves the matching `ICopilotActionExecutor`, re-evaluates `ICopilotPolicy` against `executor.RequiredCapability` (which defaults to `CopilotCapabilities.OperateActions`), and invokes `ExecuteConfirmedAsync`:

```csharp
public sealed class CancelOrderActionExecutor : ICopilotActionExecutor
{
    public string ActionType => "cancel_order";

    // Optional: defaults to CopilotCapabilities.OperateActions; override to require a custom capability.
    public string RequiredCapability => CopilotCapabilities.OperateActions;

    public async Task<ConfirmActionResponse> ExecuteConfirmedAsync(
        CopilotPrincipal principal, string argumentsJson, CancellationToken ct)
    {
        // Re-verify ownership using principal.TenantId and principal.UserId before mutating.
        return ConfirmActionResponse.Ok("Order cancelled.", resultHref: "/orders");
    }
}
```

Register both `.AddTool<CancelOrderTool>()` and `.AddActionExecutor<CancelOrderActionExecutor>()` on the profile.

---

## 5. Security Checklist

Before shipping `ME.Copilot` to production, verify every item below:

- [ ] **Identity from `ClaimsPrincipal` only**: `ICopilotPrincipalResolver` never trusts `UserId`, `Role`, or `PlanTier` from client payloads; if `requestedOrgId` is supplied, verify the user's membership in that tenant before returning a `CopilotPrincipal`.
- [ ] **Tenant & user isolation in `ICopilotStore`**: Every thread, message, and pending action query filters by both `organizationId` and `userId`.
- [ ] **Tenant isolation in every `ICopilotTool` and `ICopilotActionExecutor`**: Scope all database/service queries to `ctx.Principal.TenantId` (never query by an unchecked entity ID supplied by the LLM).
- [ ] **Untrusted external data tagging**: Any tool returning third-party or user-generated untrusted content (web pages, HTTP bodies, external tickets, scan findings) sets `ContainsUntrustedData: true`. The orchestrator automatically wraps its `LlmSummary` via `PromptSafetyWrapper.WrapUntrusted(...)` and flags any subsequent proposed action with `TriggeredAfterUntrustedData = true` so the UI displays a warning banner.
- [ ] **Secret redaction**: `CopilotOrchestrator` automatically runs `SecretRedactor.Redact` on every user message and tool summary (scrubbing `Authorization`, `Cookie`/`Set-Cookie`, query secrets, JSON secrets, Bearer tokens, JWTs, and common provider API keys such as `sk-…` and `gh[pousr]_…`). For host-specific token formats, call `SecretRedactor.Redact(text, extraPatterns)` with additional `Regex` patterns in your tools or transport, and avoid putting raw secrets into `VisualBlocks`.
- [ ] **Atomic action claiming & TTL**: `ICopilotStore.TryClaimPendingActionAsync` enforces single-execution atomicity and `ExpiresAtUtc > utcNow`.
- [ ] **Safe file downloads**: Pass generated filenames through `PromptSafetyWrapper.SanitizeFileName(...)` when building `FileDownloadBlock`.
- [ ] **Authorization & CORS**: Do not remove `[Authorize]` or use `AllowAnyOrigin()` with credentials. Supply explicit `corsPolicy` and `authPolicy` to `MapCopilotEndpoints`.
- [ ] **Audit logging**: Persist `ICopilotAuditSink` entries (`CopilotToolAuditEntry`, `CopilotActionAuditEntry`) to an immutable audit log.

---

## 6. AI Agent Quick-Start Prompt & Checklist

Use this section when instructing an AI coding agent to integrate `ME.Copilot` into a target repository.

### Copy-Paste Prompt for AI Coding Agents

> Integrate `ME.Copilot` into this ASP.NET Core + Blazor repository by following `docs/INTEGRATION_GUIDE.md` in `ME.Copilot`.
> 1. Reference `ME.Copilot.Contracts`, `ME.Copilot.Core`, `ME.Copilot.AspNetCore` in the backend host, and `ME.Copilot.Contracts`, `ME.Copilot.Blazor` in the Blazor frontend.
> 2. Create a profile marker (`ICopilotProfileMarker`) and implement `ICopilotPrincipalResolver`, `ICopilotPolicy`, `ICopilotStore`, `ICopilotLlmTransport`, `ICopilotAuditSink`, and domain `ICopilotTool`s (plus `ICopilotActionExecutor` for any write actions).
> 3. Register the profile via `builder.Services.AddCopilotProfile(...)` and map endpoints via `app.MapCopilotEndpoints<TProfileMarker>("/api/copilot", "/hubs/copilot")`.
> 4. Add `<link rel="stylesheet" href="_content/ME.Copilot.Blazor/copilot.css" />` to the host HTML, register `CopilotClientState` in DI, mount `<CopilotShell>` in the main layout, and update `CopilotPageContext` on navigation.
> 5. Build with 0 warnings/errors and verify both REST (`/api/copilot/threads`) and SignalR (`/hubs/copilot`) work end-to-end.

### Deterministic Integration Checklist (12 Steps)

1. **Add references**:
   - Backend `.csproj`: `ME.Copilot.Contracts`, `ME.Copilot.Core`, `ME.Copilot.AspNetCore`
   - Frontend `.csproj`: `ME.Copilot.Contracts`, `ME.Copilot.Blazor`
2. **Create `ICopilotProfileMarker`**: Define `public sealed class <App>CopilotProfile : ICopilotProfileMarker` with `static string ProfileName => "<name>";`.
3. **Implement `ICopilotPrincipalResolver`**: Map `ClaimsPrincipal` (+ optional `requestedOrgId`) to `CopilotPrincipal(UserId, TenantId, Role, PlanTier, IsPatBound)`.
4. **Implement `ICopilotStore`**: Implement all 10 methods scoped to `(organizationId, userId)` with atomic `TryClaimPendingActionAsync`.
5. **Implement `ICopilotPolicy`**: Return `CopilotAccessDecision` (include `CopilotCapabilities.OperateActions` — or any custom capability declared on your `ICopilotActionExecutor.RequiredCapability` — if write confirmations are enabled) and compose the system prompt in `BuildSystemPrompt`.
6. **Implement `ICopilotLlmTransport`**: Stream `CopilotLlmEvent`s (`TextDelta`, `ToolCall`, `Completed`, `Error`) from your LLM provider.
7. **Implement `ICopilotAuditSink`**: Log or persist `CopilotToolAuditEntry` and `CopilotActionAuditEntry`.
8. **Author domain `ICopilotTool`s**: Return concise `LlmSummary` + typed `CopilotVisualBlock`s; set `ContainsUntrustedData = true` for external content; for mutations, return `CopilotPendingActionDraft` and implement a matching `ICopilotActionExecutor`.
9. **Wire backend DI & routing**: Call `builder.Services.AddSignalR()`, `builder.Services.AddCopilotProfile(...)`, and `app.MapCopilotEndpoints<TProfileMarker>("/api/copilot", "/hubs/copilot")`.
10. **Add Blazor CSS asset**: `<link rel="stylesheet" href="_content/ME.Copilot.Blazor/copilot.css" />` in `index.html` or `App.razor`.
11. **Wire Blazor state & shell**: Register scoped `CopilotClientState` with `CopilotClientOptions`, render `<CopilotShell State="CopilotState" Strings="CopilotStrings.English" OnNavigate="..." />` in the layout, and call `CopilotState.UpdatePageContext(...)` on route/entity changes.
12. **Verify**: Run `dotnet build`, confirm `/api/copilot/threads` returns HTTP 200 (authenticated) and `CopilotShell` streams a response over `/hubs/copilot` with visual blocks rendering cleanly.
