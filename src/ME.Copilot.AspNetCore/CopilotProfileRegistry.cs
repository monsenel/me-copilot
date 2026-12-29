using ME.Copilot.AspNetCore.Abstractions;
using ME.Copilot.Core.Abstractions;
using ME.Copilot.Core.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ME.Copilot.AspNetCore;

/// <summary>Identifies a named Copilot profile for generic hubs and endpoint mapping.</summary>
public interface ICopilotProfileMarker
{
    static abstract string ProfileName { get; }
}

/// <summary>Marker service proving a named profile was registered.</summary>
public sealed record CopilotProfileRegistration(string ProfileName);

/// <summary>Scoped accessor over keyed profile services. Profiles are physically isolated by key.</summary>
public sealed class CopilotProfileRegistry
{
    private readonly IServiceProvider _services;

    public CopilotProfileRegistry(IServiceProvider services) => _services = services;

    public bool IsRegistered(string profileName) =>
        _services.GetKeyedService<CopilotProfileRegistration>(profileName) is not null;

    public IReadOnlyList<ICopilotTool> GetTools(string profileName) =>
        _services.GetKeyedServices<ICopilotTool>(profileName).ToList();

    public IReadOnlyList<ICopilotActionExecutor> GetActionExecutors(string profileName) =>
        _services.GetKeyedServices<ICopilotActionExecutor>(profileName).ToList();

    public ICopilotPolicy GetPolicy(string profileName) =>
        _services.GetRequiredKeyedService<ICopilotPolicy>(profileName);

    public CopilotOrchestrator GetOrchestrator(string profileName) =>
        _services.GetRequiredKeyedService<CopilotOrchestrator>(profileName);
}

/// <summary>Fluent configuration for one isolated Copilot profile.</summary>
public sealed class CopilotProfileBuilder
{
    private readonly string _profileName;
    private readonly IServiceCollection _services;
    private readonly List<Type> _toolTypes = [];
    private readonly List<ICopilotTool> _toolInstances = [];
    private readonly List<Type> _executorTypes = [];
    private readonly List<ICopilotActionExecutor> _executorInstances = [];

    private Type? _policyType;
    private ICopilotPolicy? _policyInstance;
    private Type? _storeType;
    private ICopilotStore? _storeInstance;
    private Type? _transportType;
    private ICopilotLlmTransport? _transportInstance;
    private Type? _auditType;
    private ICopilotAuditSink? _auditInstance;
    private Type? _resolverType;
    private ICopilotPrincipalResolver? _resolverInstance;

    internal CopilotProfileBuilder(string profileName, IServiceCollection services)
    {
        _profileName = profileName;
        _services = services;
    }

    public CopilotProfileBuilder AddTool<TTool>() where TTool : class, ICopilotTool
    {
        _toolTypes.Add(typeof(TTool));
        return this;
    }

    public CopilotProfileBuilder AddTool(ICopilotTool tool)
    {
        _toolInstances.Add(tool);
        return this;
    }

    public CopilotProfileBuilder AddActionExecutor<TExecutor>() where TExecutor : class, ICopilotActionExecutor
    {
        _executorTypes.Add(typeof(TExecutor));
        return this;
    }

    public CopilotProfileBuilder AddActionExecutor(ICopilotActionExecutor executor)
    {
        _executorInstances.Add(executor);
        return this;
    }

    public CopilotProfileBuilder UsePolicy<TPolicy>() where TPolicy : class, ICopilotPolicy
    {
        _policyType = typeof(TPolicy);
        _policyInstance = null;
        return this;
    }

    public CopilotProfileBuilder UsePolicy(ICopilotPolicy policy)
    {
        _policyInstance = policy;
        _policyType = null;
        return this;
    }

    public CopilotProfileBuilder UseStore<TStore>() where TStore : class, ICopilotStore
    {
        _storeType = typeof(TStore);
        _storeInstance = null;
        return this;
    }

    public CopilotProfileBuilder UseStore(ICopilotStore store)
    {
        _storeInstance = store;
        _storeType = null;
        return this;
    }

    public CopilotProfileBuilder UseLlmTransport<TTransport>() where TTransport : class, ICopilotLlmTransport
    {
        _transportType = typeof(TTransport);
        _transportInstance = null;
        return this;
    }

    public CopilotProfileBuilder UseLlmTransport(ICopilotLlmTransport transport)
    {
        _transportInstance = transport;
        _transportType = null;
        return this;
    }

    public CopilotProfileBuilder UseAuditSink<TSink>() where TSink : class, ICopilotAuditSink
    {
        _auditType = typeof(TSink);
        _auditInstance = null;
        return this;
    }

    public CopilotProfileBuilder UseAuditSink(ICopilotAuditSink sink)
    {
        _auditInstance = sink;
        _auditType = null;
        return this;
    }

    public CopilotProfileBuilder UsePrincipalResolver<TResolver>() where TResolver : class, ICopilotPrincipalResolver
    {
        _resolverType = typeof(TResolver);
        _resolverInstance = null;
        return this;
    }

    public CopilotProfileBuilder UsePrincipalResolver(ICopilotPrincipalResolver resolver)
    {
        _resolverInstance = resolver;
        _resolverType = null;
        return this;
    }

    internal void Register()
    {
        foreach (var instance in _toolInstances)
            _services.AddKeyedSingleton<ICopilotTool>(_profileName, instance);
        foreach (var type in _toolTypes)
        {
            _services.AddKeyedScoped<ICopilotTool>(_profileName,
                (sp, _) => (ICopilotTool)ActivatorUtilities.CreateInstance(sp, type));
        }

        foreach (var instance in _executorInstances)
            _services.AddKeyedSingleton<ICopilotActionExecutor>(_profileName, instance);
        foreach (var type in _executorTypes)
        {
            _services.AddKeyedScoped<ICopilotActionExecutor>(_profileName,
                (sp, _) => (ICopilotActionExecutor)ActivatorUtilities.CreateInstance(sp, type));
        }

        RegisterSingle<ICopilotPolicy>(_policyType, _policyInstance);
        RegisterSingle<ICopilotStore>(_storeType, _storeInstance);
        RegisterSingle<ICopilotLlmTransport>(_transportType, _transportInstance);
        RegisterSingle<ICopilotAuditSink>(_auditType, _auditInstance);
        RegisterSingle<ICopilotPrincipalResolver>(_resolverType, _resolverInstance);

        _services.AddKeyedScoped<CopilotOrchestrator>(_profileName, (sp, _) => new CopilotOrchestrator(
            sp.GetKeyedServices<ICopilotTool>(_profileName),
            sp.GetKeyedServices<ICopilotActionExecutor>(_profileName),
            sp.GetRequiredKeyedService<ICopilotLlmTransport>(_profileName),
            sp.GetRequiredKeyedService<ICopilotPolicy>(_profileName),
            sp.GetRequiredKeyedService<ICopilotStore>(_profileName),
            sp.GetRequiredKeyedService<ICopilotAuditSink>(_profileName),
            sp.GetService<ILogger<CopilotOrchestrator>>() ?? NullLogger<CopilotOrchestrator>.Instance));

        _services.AddKeyedSingleton<CopilotProfileRegistration>(_profileName, new CopilotProfileRegistration(_profileName));
    }

    private void RegisterSingle<TService>(Type? implementationType, TService? instance) where TService : class
    {
        if (instance is not null)
        {
            _services.AddKeyedSingleton<TService>(_profileName, instance);
            return;
        }

        if (implementationType is not null)
        {
            _services.AddKeyedScoped<TService>(_profileName,
                (sp, _) => (TService)ActivatorUtilities.CreateInstance(sp, implementationType));
        }
    }
}

public static class CopilotProfileServiceCollectionExtensions
{
    /// <summary>Registers an isolated Copilot profile keyed by name in .NET 8 keyed DI.</summary>
    public static IServiceCollection AddCopilotProfile(
        this IServiceCollection services,
        string profileName,
        Action<CopilotProfileBuilder> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileName);
        ArgumentNullException.ThrowIfNull(configure);

        var builder = new CopilotProfileBuilder(profileName, services);
        configure(builder);
        builder.Register();
        services.TryAddScoped<CopilotProfileRegistry>();
        return services;
    }
}
