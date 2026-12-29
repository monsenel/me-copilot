using ME.Copilot.AspNetCore;
using ME.Copilot.AspNetCore.Endpoints;
using ME.Copilot.Blazor.Services;
using ME.Copilot.Demo.Components;
using ME.Copilot.Demo.Copilot;
using ME.Copilot.Demo.Copilot.Tools;
using ME.Copilot.Demo.Data;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddSignalR();
builder.Services.AddHttpClient();

// Zero-login demo auth scheme so [Authorize] on Copilot endpoints and SignalR hub works out of the box.
builder.Services
    .AddAuthentication(DemoAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoAuthenticationHandler>(
        DemoAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddAuthorization();

// Seeded in-memory commerce data shared by pages and Copilot tools.
builder.Services.AddSingleton<DemoCatalogStore>();

// Persist demo Copilot threads in memory across HTTP and SignalR scopes.
var inMemoryStore = new InMemoryCopilotStore();

// Register the ME.Copilot backend profile.
builder.Services.AddCopilotProfile(DemoCopilotProfile.ProfileName, profile =>
{
    profile
        .UseStore(inMemoryStore)
        .UsePrincipalResolver<DemoPrincipalResolver>()
        .UsePolicy<DemoCopilotPolicy>()
        .UseAuditSink<DemoAuditSink>()
        .UseLlmTransport<DemoLlmTransport>()
        .AddTool<GetDashboardSummaryTool>()
        .AddTool<SearchProductsTool>()
        .AddTool<ListOrdersTool>()
        .AddTool<GetCustomerStatsTool>()
        .AddTool<RenderChartTool>();
});

// Register ME.Copilot.Blazor client state (resolves same-origin against NavigationManager.BaseUri).
builder.Services.AddSingleton(new CopilotClientOptions
{
    ApiBaseUrl = "/",
    ApiPrefix = "api/copilot",
    HubPath = "hubs/copilot",
    PageLabelResolver = ctx =>
    {
        var isPersian = string.Equals(ctx.Language, "fa", StringComparison.OrdinalIgnoreCase);
        var route = (ctx.Route ?? "/").TrimEnd('/');
        if (string.IsNullOrEmpty(route))
            route = "/";

        return route.ToLowerInvariant() switch
        {
            "/products" => isPersian ? "محصولات" : "Products",
            "/orders" => isPersian ? "سفارش‌ها" : "Orders",
            "/customers" => isPersian ? "مشتریان" : "Customers",
            _ => isPersian ? "داشبورد" : "Dashboard",
        };
    },
    SuggestedPromptsResolver = ctx =>
    {
        var isPersian = string.Equals(ctx.Language, "fa", StringComparison.OrdinalIgnoreCase);
        var route = (ctx.Route ?? "/").TrimEnd('/');
        if (string.IsNullOrEmpty(route))
            route = "/";

        return route.ToLowerInvariant() switch
        {
            "/products" => isPersian
                ? [
                    "محصولات با کمبود موجودی کدام‌ها هستند؟",
                    "محصولات ناموجود را نشان بده",
                    "خلاصه وضعیت داشبورد و درآمد فروشگاه را نشان بده",
                ]
                : [
                    "Which products have low stock?",
                    "Show out of stock products",
                    "Show me the store dashboard summary",
                ],
            "/orders" => isPersian
                ? [
                    "فهرست سفارش‌های اخیر را نمایش بده",
                    "سفارش‌های در انتظار را نشان بده",
                    "سفارش‌های در حال پردازش کدام‌ها هستند؟",
                ]
                : [
                    "List the recent orders",
                    "Show pending orders",
                    "Show processing orders",
                ],
            "/customers" => isPersian
                ? [
                    "آمار مشتریان Enterprise را نشان بده",
                    "وضعیت مشتریان فعال را بر اساس بخش نشان بده",
                    "خلاصه وضعیت داشبورد و درآمد فروشگاه را نشان بده",
                ]
                : [
                    "Show Enterprise customer stats",
                    "List active customers by segment",
                    "Show me the store dashboard summary",
                ],
            _ => isPersian
                ? [
                    "خلاصه وضعیت داشبورد و درآمد فروشگاه را نشان بده",
                    "محصولات با کمبود موجودی کدام‌ها هستند؟",
                    "فهرست سفارش‌های اخیر را نمایش بده",
                ]
                : [
                    "Show me the store dashboard summary",
                    "Which products have low stock?",
                    "List the recent orders",
                ],
        };
    },
});
builder.Services.AddScoped<CopilotClientState>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Map ME.Copilot REST endpoints (/api/copilot/*) and SignalR hub (/hubs/copilot).
app.MapCopilotEndpoints<DemoCopilotProfile>("/api/copilot", "/hubs/copilot");

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
