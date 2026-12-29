using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ME.Copilot.Demo.Copilot;

/// <summary>
/// Zero-friction authentication handler for the standalone demo so Copilot endpoints
/// and SignalR hub work immediately without a login screen.
/// Replace with your host's real Cookie/JWT authentication in production.
/// </summary>
public sealed class DemoAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Demo";
    public static readonly Guid DemoUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid DemoTenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public DemoAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, DemoUserId.ToString()),
            new(ClaimTypes.Name, "Alex Morgan"),
            new(ClaimTypes.Role, "Owner"),
            new("org_id", DemoTenantId.ToString()),
        ];

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
