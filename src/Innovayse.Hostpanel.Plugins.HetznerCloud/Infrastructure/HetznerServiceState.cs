using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>
/// Keeps the state of the services in the plugin's own store: a suspension is a key that exists or does not, and the
/// resume marker of a plan change is a key whose value says whether the server ran before the change.
/// </summary>
internal sealed class HetznerServiceState : IHetznerServiceState
{
    /// <summary>The plugin's own store, which the host keeps.</summary>
    private readonly IPluginStore _store;

    /// <summary>Initializes the state.</summary>
    /// <param name="store">The plugin's own store.</param>
    public HetznerServiceState(IPluginStore store)
    {
        _store = store;
    }

    /// <inheritdoc/>
    public async Task<bool> IsSuspendedAsync(int serviceId, CancellationToken ct)
    {
        return await _store.GetAsync(HetznerStoreKeys.Suspended(serviceId), ct) is not null;
    }

    /// <inheritdoc/>
    public async Task SetSuspendedAsync(int serviceId, bool suspended, CancellationToken ct)
    {
        if (suspended)
        {
            await _store.SetAsync(HetznerStoreKeys.Suspended(serviceId), HetznerStoreKeys.Marked, ct);
        }
        else
        {
            await _store.RemoveAsync(HetznerStoreKeys.Suspended(serviceId), ct);
        }
    }

    /// <inheritdoc/>
    public async Task<HetznerPlanChangeMark> PlanChangeOfAsync(int serviceId, CancellationToken ct)
    {
        var value = await _store.GetAsync(HetznerStoreKeys.PlanChange(serviceId), ct);
        return value switch
        {
            HetznerStoreKeys.PlanChangeWasRunning => HetznerPlanChangeMark.WasRunning,
            HetznerStoreKeys.PlanChangeWasOff => HetznerPlanChangeMark.WasOff,
            _ => HetznerPlanChangeMark.None,
        };
    }

    /// <inheritdoc/>
    public async Task SetPlanChangeAsync(int serviceId, HetznerPlanChangeMark mark, CancellationToken ct)
    {
        if (mark == HetznerPlanChangeMark.None)
        {
            await _store.RemoveAsync(HetznerStoreKeys.PlanChange(serviceId), ct);
        }
        else
        {
            await _store.SetAsync(HetznerStoreKeys.PlanChange(serviceId), HetznerStoreKeys.ValueOf(mark), ct);
        }
    }

    /// <inheritdoc/>
    public async Task ClearAsync(int serviceId, CancellationToken ct)
    {
        await _store.RemoveAsync(HetznerStoreKeys.Suspended(serviceId), ct);
        await _store.RemoveAsync(HetznerStoreKeys.PlanChange(serviceId), ct);
    }
}
