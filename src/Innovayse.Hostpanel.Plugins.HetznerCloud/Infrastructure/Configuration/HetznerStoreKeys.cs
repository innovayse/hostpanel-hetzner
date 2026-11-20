using System.Globalization;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// The keys the plugin writes in its own store: one per service and kind of state, so a key exists only while the state
/// holds. The store is scoped to the plugin, so the keys carry no plugin prefix.
/// </summary>
public static class HetznerStoreKeys
{
    /// <summary>The value stored under the key of a suspended service; only its presence is read.</summary>
    public const string Marked = "1";

    /// <summary>The value of the plan change key for a server that was running when the change began.</summary>
    public const string PlanChangeWasRunning = "was-running";

    /// <summary>The value of the plan change key for a server that was off when the change began.</summary>
    public const string PlanChangeWasOff = "was-off";

    /// <summary>The start of the key that marks a suspended service.</summary>
    private const string SuspendedPrefix = "suspended:";

    /// <summary>The start of the key that holds the resume marker of a plan change.</summary>
    private const string PlanChangePrefix = "plan-change:";

    /// <summary>Builds the key that marks a service as suspended.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>The key.</returns>
    public static string Suspended(int serviceId)
    {
        return SuspendedPrefix + serviceId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Builds the key that holds the resume marker of a plan change.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>The key.</returns>
    public static string PlanChange(int serviceId)
    {
        return PlanChangePrefix + serviceId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Tells the text the store holds for a marker.</summary>
    /// <param name="mark">The marker, which is not <see cref="HetznerPlanChangeMark.None"/>.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mark"/> has no text.</exception>
    public static string ValueOf(HetznerPlanChangeMark mark)
    {
        return mark switch
        {
            HetznerPlanChangeMark.WasRunning => PlanChangeWasRunning,
            HetznerPlanChangeMark.WasOff => PlanChangeWasOff,
            _ => throw new ArgumentOutOfRangeException(nameof(mark), mark, "The marker has no stored text."),
        };
    }
}
