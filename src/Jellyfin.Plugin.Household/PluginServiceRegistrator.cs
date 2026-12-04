using Jellyfin.Data.Events.Users;
using Jellyfin.Plugin.Household.Data;
using Jellyfin.Plugin.Household.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Household;

public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<HouseholdDb>();
        serviceCollection.AddSingleton<HouseholdStore>();
        serviceCollection.AddSingleton<AvatarLibrary>();
        serviceCollection.AddSingleton<HouseholdService>();
        serviceCollection.AddScoped<IEventConsumer<UserDeletedEventArgs>, HouseholdUserCleanup>();
        serviceCollection.AddHostedService<HouseholdPlans>();
    }
}

/// <summary>A deleted Jellyfin account leaves its household (the admin role passes on), and its invites, PIN and log entries go.</summary>
public sealed class HouseholdUserCleanup : IEventConsumer<UserDeletedEventArgs>
{
    private readonly HouseholdStore _store;
    private readonly HouseholdService _svc;
    private readonly ILogger<HouseholdUserCleanup> _log;

    public HouseholdUserCleanup(HouseholdStore store, HouseholdService svc, ILogger<HouseholdUserCleanup> log)
    {
        _store = store;
        _svc = svc;
        _log = log;
    }

    public Task OnEvent(UserDeletedEventArgs eventArgs)
    {
        try
        {
            _svc.OnUserDeleted(eventArgs.Argument.Id.ToString("N"));
        }
        catch (Exception e)
        {
            _log.LogError("[household] clean-up for a deleted account failed ({Type})", e.GetType().Name);
        }

        return Task.CompletedTask;
    }
}
