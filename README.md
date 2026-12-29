# ME.Copilot

English | [فارسی](README.fa.md)

**ME.Copilot** is a host-agnostic, security-first AI Copilot framework for **.NET 10**, **ASP.NET Core**, and **Blazor** applications. It separates wire contracts, orchestration, ASP.NET Core endpoints/SignalR streaming, and Blazor UI into four decoupled libraries so application teams can embed a streaming, tool-calling, multi-tenant Copilot with strongly-typed visual blocks and two-phase human-in-the-loop (HITL) write actions.

![ME.Copilot docked side panel on the demo dashboard showing a streamed Markdown response alongside KPI strip, bar chart, and navigation link blocks](docs/screenshots/dashboard-copilot.png)
*Docked Copilot panel on the standalone demo dashboard (`samples/ME.Copilot.Demo`), rendering a streamed summary together with `KpiStripBlock`, `ChartBlock`, and `LinkListBlock` components using the built-in zero-key transport.*

## Key Capabilities

- **Streaming, bounded tool-calling orchestration**: Runs a deterministic tool loop (`MaxToolIterations = 5`), streams typed events (`IAsyncEnumerable<CopilotStreamEvent>`) over SignalR (`CopilotHub<TProfileMarker>`), deduplicates repeated visual blocks (both within a turn and across consecutive follow-up turns when new blocks are produced), and emits visual blocks after assistant text streaming completes to prevent layout jumps.
- **Strongly-typed visual blocks (no raw HTML from LLMs)**: Backend tools return polymorphic records (`KpiStripBlock`, `ChartBlock` with bar/line/multi-color donut views, `TableBlock`, `FileDownloadBlock`, `ActionCardBlock`, `UpsellCardBlock`, `LinkListBlock`) rendered by compiled Blazor components. Free-form text is rendered with the XSS-safe `CopilotMarkdownRenderer` (supporting headings, lists, fenced code blocks, and GFM pipe tables), emitting links only for safe relative (`/...`) or `https://` URLs.
- **Two-phase human-in-the-loop (HITL) actions**: Write tools return a `CopilotPendingActionDraft`. `CopilotOrchestrator` persists it with a 10-minute TTL (`PendingActionTtlMinutes = 10`) and emits an `ActionCardBlock`. Execution occurs only after explicit user confirmation via `ICopilotActionExecutor`.
- **Defense-in-depth security**:
  - Automatic secret redaction (`SecretRedactor`) on incoming user messages and outgoing tool results, covering `Authorization`/`Cookie` headers, query/JSON secrets, bearer tokens, JWTs, common provider key prefixes, and optional host `extraPatterns`.
  - Prompt-injection isolation (`PromptSafetyWrapper.WrapUntrusted`) and download filename sanitization (`PromptSafetyWrapper.SanitizeFileName`).
  - Capability-based tool and action filtering (`ICopilotPolicy`, `ICopilotActionExecutor.RequiredCapability`).
  - Profile-isolated .NET 10 keyed dependency injection (`AddCopilotProfile`).
- **Ready-to-use Blazor UI & bilingual localization**: Includes `CopilotShell` with floating compact and resizable docked side-panel modes, server-paginated and searchable conversation history (`CopilotHistoryView`), context-aware page labels and suggested prompts (`PageLabelResolver`, `SuggestedPromptsResolver`), CSS token theming (`copilot.css`), full RTL/LTR switching, and built-in English and Persian strings (`CopilotStrings.English`, `CopilotStrings.Persian`).
- **Jalali date range helper**: Includes `JalaliDateRangeParser` in `ME.Copilot.Core` for parsing Persian/Jalali dates alongside ISO timestamps.

## Product Previews

All screenshots below are captured directly from the local `samples/ME.Copilot.Demo` application running with synthetic in-memory data and no external API keys.

### Store Dashboard (Initial View)

![Clean ME Commerce demo dashboard showing net revenue, active orders, low-stock count, active customers, quick-ask buttons, recent orders table, and the Copilot trigger button in the bottom corner](docs/screenshots/dashboard.png)
*Default landing view at `/` before opening the Copilot panel. Clicking the bottom-corner trigger or **Ask Copilot** opens `CopilotShell` with context set to the current route.*

### Products Catalog with Docked Tool Table

![Products catalog page alongside the docked Copilot panel displaying a streamed answer, KPI strip, and low-stock TableBlock](docs/screenshots/copilot-products-table.png)
*Page-aware tool call (`search_products`) on `/products`, returning a Markdown summary, a 3-item `KpiStripBlock`, and a typed `TableBlock` with stock status badges.*

### Orders Filtering in Context

![Recent orders page alongside the docked Copilot panel showing processing orders in a KPI strip and typed table](docs/screenshots/orders-copilot.png)
*Context-aware query (`list_orders`) on `/orders`, displaying matching orders and totals inside the docked panel.*

### Conversation History & Search

![Customers directory page with the Copilot conversation history panel listing searchable threads grouped by Today](docs/screenshots/copilot-history.png)
*Built-in `CopilotHistoryView` wired to `/api/copilot/threads`, supporting search and server-side pagination.*

### Persian (فارسی) & RTL Support

![Persian right-to-left demo dashboard with the docked Copilot panel docked on the left responding to a Persian inventory question](docs/screenshots/copilot-persian-rtl.png)
*Toggling the demo to Persian switches `dir="rtl"`, swaps `CopilotStrings` to localized Persian copy, docks the panel on the inline-end side, and routes Persian prompts through the same tool pipeline.*

## Architecture & Repository Structure

```text
ME.Copilot.slnx
├── Directory.Build.props                # Shared net10.0, Nullable, TreatWarningsAsErrors, lock files
├── src/
│   ├── ME.Copilot.Contracts/            # Wire DTOs, stream events, page context, visual block types
│   ├── ME.Copilot.Core/                 # CopilotOrchestrator, host abstractions, security, Jalali dates
│   ├── ME.Copilot.AspNetCore/           # Keyed DI profiles, Minimal API endpoints, SignalR CopilotHub
│   └── ME.Copilot.Blazor/               # Razor Class Library: CopilotShell, block views, CSS/JS assets
├── samples/
│   └── ME.Copilot.Demo/                 # Standalone InteractiveServer demo app (in-memory, zero-key)
├── tests/
│   └── ME.Copilot.Tests/                # xUnit test suite (105 tests)
├── scripts/
│   └── screenshots/                     # Minimal playwright-core script to refresh README screenshots
└── docs/
    ├── INTEGRATION_GUIDE.md             # Backend, frontend, tool authoring & security checklist
    └── screenshots/                     # Captured PNG previews referenced by README.md and README.fa.md
```

### Technology Stack

| Layer | Technology |
| --- | --- |
| Runtime & Language | .NET 10 (`net10.0`), C# (`latest`, `Nullable` enabled, `TreatWarningsAsErrors`) |
| Core & Backend Host | `Microsoft.Extensions.Logging.Abstractions` 10.0.16, ASP.NET Core Minimal APIs & SignalR (`Microsoft.AspNetCore.App`) |
| Frontend Library | Blazor Razor Class Library (`Microsoft.AspNetCore.Components.Web` 10.0.16, `Microsoft.AspNetCore.SignalR.Client` 10.0.16) |
| Demo App | ASP.NET Core Blazor Web App (`InteractiveServer`) with in-memory store & dual-mode LLM transport |
| Tests | xUnit (`xunit` 2.9.3, `Microsoft.NET.Test.Sdk` 17.14.1) |
| Screenshot Automation | `playwright-core` (dev-only helper under `scripts/screenshots/`) |

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (verified with .NET SDK `10.0.401` targeting `net10.0`)
- Optional, for refreshing README screenshots only: Node.js & npm (verified with Node `v24.24.0` and npm `11.21.3`) plus Chromium (either Playwright-installed or an existing local Chromium binary).

## Quick Start

Commands below were executed and verified in this repository checkout.

### Build and Test

```bash
dotnet build samples/ME.Copilot.Demo/ME.Copilot.Demo.csproj --no-restore
dotnet test ME.Copilot.slnx --no-restore
```

If dependencies have not been restored yet in a fresh clone, run:

```bash
dotnet restore ME.Copilot.slnx
dotnet build ME.Copilot.slnx
dotnet test ME.Copilot.slnx
```

The unit test suite currently reports **105 passed, 0 failed, 0 skipped**.

### Run the Demo Application

```bash
dotnet run --project samples/ME.Copilot.Demo
```

Open `http://localhost:5088` in your browser (configured in `samples/ME.Copilot.Demo/Properties/launchSettings.json`). No database, Docker container, or API key is required for the default mode:

- **Demo pages**: `/` (Dashboard), `/products` (Products Catalog), `/orders` (Recent Orders), `/customers` (Customers Directory).
- **Demo tools**: `get_dashboard_summary`, `search_products`, `list_orders`, `get_customer_stats`, `render_chart`.
- **Auth in demo**: Uses `DemoAuthenticationHandler` so `[Authorize]` endpoints work without a login screen. Replace it with real authentication before deploying to any shared or production environment.

### Optional OpenAI-Compatible / OpenRouter Streaming Mode

`DemoLlmTransport` supports an optional OpenAI-compatible streaming client configured under `Copilot:OpenAi` in `samples/ME.Copilot.Demo/appsettings.json` (`BaseUrl` defaults to `https://openrouter.ai/api/v1`, `ApiKey`, `Model`). Leave `ApiKey` empty to keep the built-in local English/Persian tool router active.

> **Security note**: Never commit real API keys into `appsettings.json`. Place local development keys in `samples/ME.Copilot.Demo/appsettings.Development.json` (ignored by `.gitignore`), use `dotnet user-secrets`, or pass environment variables (for example, `Copilot__OpenAi__ApiKey`).

## Endpoints & Integration

`MapCopilotEndpoints<TProfileMarker>(apiPrefix, hubPath, corsPolicy, authPolicy)` in `src/ME.Copilot.AspNetCore/Endpoints/CopilotEndpointExtensions.cs` registers:

| Method / Transport | Route (relative to `apiPrefix`) | Purpose |
| --- | --- | --- |
| `GET` | `/threads?page=&pageSize=&search=` | List paginated conversation threads for the resolved principal |
| `GET` | `/threads/{threadId:guid}` | Retrieve a single thread and its message/block history |
| `DELETE` | `/threads/{threadId:guid}` | Soft/hard-delete a thread via `ICopilotStore` |
| `POST` | `/actions/{actionId:guid}/confirm` | Confirm and execute a pending HITL action |
| `POST` | `/actions/{actionId:guid}/cancel` | Cancel a pending HITL action |
| SignalR Hub | `hubPath` (e.g. `/hubs/copilot`) | `StreamChat` streaming `IAsyncEnumerable<CopilotStreamEvent>` |

All mapped endpoints and the SignalR hub require authorization by default. Host organization context can be supplied with the `X-Organization-Id` header or the `organizationId` query parameter and is validated by your `ICopilotPrincipalResolver`.

See [`docs/INTEGRATION_GUIDE.md`](docs/INTEGRATION_GUIDE.md) for:

- Implementing the required host abstractions (`ICopilotPrincipalResolver`, `ICopilotPolicy`, `ICopilotStore`, `ICopilotLlmTransport`, `ICopilotAuditSink`, `ICopilotTool`, and optional `ICopilotActionExecutor`).
- Registering isolated profiles with `AddCopilotProfile`.
- Wiring `<CopilotShell>` and CSS variables (`--copilot-*`) in Blazor.
- Tool authoring and security checklist.

## Development Commands

| Task | Command | Status |
| --- | --- | --- |
| Build demo project | `dotnet build samples/ME.Copilot.Demo/ME.Copilot.Demo.csproj --no-restore` | Verified (0 warnings, 0 errors) |
| Run unit tests | `dotnet test ME.Copilot.slnx --no-restore` | Verified (105 passed) |
| Run demo app | `dotnet run --project samples/ME.Copilot.Demo` | Verified on `http://127.0.0.1:5099` via script (`launchSettings.json` defaults to `http://localhost:5088`) |
| Refresh screenshots | `npm --prefix scripts/screenshots run docs:screenshots` | Verified (6 PNGs generated) |

## Refreshing README Screenshots (Playwright)

Screenshots under `docs/screenshots/` are generated reproducibly by `scripts/screenshots/capture.mjs` using `playwright-core` against the live local `samples/ME.Copilot.Demo` app with synthetic data, fixed desktop viewport (`1440×900`, `deviceScaleFactor: 2`), UTC timezone, and disabled animations.

```bash
# 1. Install the isolated dev-only dependency (does not modify .NET lockfiles)
npm --prefix scripts/screenshots install

# 2. Ensure the demo app is built
dotnet build samples/ME.Copilot.Demo/ME.Copilot.Demo.csproj --no-restore

# 3. Capture all 6 screenshots (starts the demo on http://127.0.0.1:5099 by default)
npm --prefix scripts/screenshots run docs:screenshots
```

Optional environment variables supported by `capture.mjs`:

- `DEMO_BASE_URL`: Override the local URL (default: `http://127.0.0.1:5099`).
- `SKIP_SERVER=1`: Attach to an already-running local demo instance instead of spawning one.
- `PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH`: Point to a specific Chromium binary if not cached under `~/.cache/ms-playwright/`.

If no cached Chromium exists, install one with:

```bash
npx --prefix scripts/screenshots playwright-core install chromium
```

## Security Notes

- The demo app (`samples/ME.Copilot.Demo`) uses `DemoAuthenticationHandler`, an in-memory store, and hardcoded synthetic commerce data (`DemoCatalogStore.cs`). It is intended only for local development and documentation previews.
- No production credentials, private URLs, or real user data are included in the screenshots or documentation.
- When integrating into a real host application, replace `DemoAuthenticationHandler`, enforce tenant/user authorization in `ICopilotPrincipalResolver` and `ICopilotStore`, keep LLM API keys outside source control, and review untrusted tool outputs before confirming write actions.

## Contributing

No `CONTRIBUTING.md` file or formal contribution policy was found in this repository. Before submitting changes, ensure `dotnet build ME.Copilot.slnx` and `dotnet test ME.Copilot.slnx` pass (note that `Directory.Build.props` enables `TreatWarningsAsErrors` and `EnforceCodeStyleInBuild`).

## License

This repository is licensed under the **MIT + NO CLAUDE License (MITNC-1.0)** — see [`LICENSE`](LICENSE) for full terms.

> Note: Because MITNC-1.0 includes an exclusion clause for Anthropic, PBC, it is a source-available license rather than an OSI-approved open-source license.
