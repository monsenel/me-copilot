using ME.Copilot.AspNetCore;

namespace ME.Copilot.Demo.Copilot;

/// <summary>Marker type identifying the demo Copilot profile for keyed DI and endpoint mapping.</summary>
public sealed class DemoCopilotProfile : ICopilotProfileMarker
{
    public static string ProfileName => "demo";
}
