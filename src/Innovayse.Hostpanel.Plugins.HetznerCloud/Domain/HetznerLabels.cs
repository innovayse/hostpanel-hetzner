using System.Globalization;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// The labels the plugin keeps on a Hetzner Cloud server. The first records which Hostpanel service created the server,
/// which is how a retried create tells its own earlier attempt from a server a stranger named the same. The second
/// records that the host suspended the server, because Hetzner Cloud has no suspension of its own. The third is the
/// resume marker of a plan change: it is written before the server is powered off and removed after the change is
/// finished, so an interrupted change is finished by its retry.
/// </summary>
public static class HetznerLabels
{
    /// <summary>The label key that holds the id of the service the server was created for.</summary>
    public const string ServiceKey = "hostpanel-service";

    /// <summary>The label key that marks a suspended server.</summary>
    public const string SuspendedKey = "hostpanel-suspended";

    /// <summary>The value of <see cref="SuspendedKey"/> on a suspended server.</summary>
    public const string SuspendedValue = "true";

    /// <summary>The label key that marks a server whose plan change has begun and is not yet finished.</summary>
    public const string PlanChangeKey = "hostpanel-plan-change";

    /// <summary>The value of <see cref="PlanChangeKey"/> for a server that was running when the change began.</summary>
    public const string PlanChangeWasRunningValue = "was-running";

    /// <summary>The value of <see cref="PlanChangeKey"/> for a server that was off when the change began.</summary>
    public const string PlanChangeWasOffValue = "was-off";

    /// <summary>Builds the labels a new server is created with.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>The labels.</returns>
    public static IReadOnlyDictionary<string, string> ForNewServer(int serviceId)
    {
        return new Dictionary<string, string> { [ServiceKey] = serviceId.ToString(CultureInfo.InvariantCulture) };
    }

    /// <summary>Tells whether the labels mark the server as suspended.</summary>
    /// <param name="labels">The labels of a server.</param>
    /// <returns><see langword="true"/> when the server is suspended.</returns>
    public static bool IsSuspended(IReadOnlyDictionary<string, string> labels)
    {
        return labels.TryGetValue(SuspendedKey, out var value) && value == SuspendedValue;
    }

    /// <summary>Tells whether the labels record the service as the one the server was created for.</summary>
    /// <param name="labels">The labels of a server.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns><see langword="true"/> when the server belongs to the service.</returns>
    public static bool IsOwnedBy(IReadOnlyDictionary<string, string> labels, int serviceId)
    {
        var wanted = serviceId.ToString(CultureInfo.InvariantCulture);
        return labels.TryGetValue(ServiceKey, out var value) && value == wanted;
    }

    /// <summary>Reads the resume marker of a plan change.</summary>
    /// <param name="labels">The labels of a server.</param>
    /// <returns>
    /// What the marker says; <see cref="HetznerPlanChangeMark.None"/> when there is none or it holds a value the plugin
    /// did not write.
    /// </returns>
    public static HetznerPlanChangeMark PlanChangeOf(IReadOnlyDictionary<string, string> labels)
    {
        labels.TryGetValue(PlanChangeKey, out var value);
        return value switch
        {
            PlanChangeWasRunningValue => HetznerPlanChangeMark.WasRunning,
            PlanChangeWasOffValue => HetznerPlanChangeMark.WasOff,
            _ => HetznerPlanChangeMark.None,
        };
    }

    /// <summary>
    /// Builds the full label set after a suspension or its lifting. Hetzner Cloud replaces all labels of a server at
    /// once, so every other label the server carries is kept.
    /// </summary>
    /// <param name="labels">The labels the server carries now.</param>
    /// <param name="suspended">
    /// <see langword="true"/> to mark the server as suspended, <see langword="false"/> to remove the mark.
    /// </param>
    /// <returns>The labels to write.</returns>
    public static IReadOnlyDictionary<string, string> WithSuspended(
        IReadOnlyDictionary<string, string> labels,
        bool suspended)
    {
        var next = new Dictionary<string, string>(labels, StringComparer.Ordinal);
        if (suspended)
        {
            next[SuspendedKey] = SuspendedValue;
        }
        else
        {
            next.Remove(SuspendedKey);
        }

        return next;
    }

    /// <summary>
    /// Builds the full label set after the resume marker of a plan change is written or removed. Every other label the
    /// server carries is kept.
    /// </summary>
    /// <param name="labels">The labels the server carries now.</param>
    /// <param name="mark">The marker to write; <see cref="HetznerPlanChangeMark.None"/> removes it.</param>
    /// <returns>The labels to write.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mark"/> is not a value of the enum.</exception>
    public static IReadOnlyDictionary<string, string> WithPlanChange(
        IReadOnlyDictionary<string, string> labels,
        HetznerPlanChangeMark mark)
    {
        var next = new Dictionary<string, string>(labels, StringComparer.Ordinal);
        switch (mark)
        {
            case HetznerPlanChangeMark.None:
                next.Remove(PlanChangeKey);
                break;
            case HetznerPlanChangeMark.WasRunning:
                next[PlanChangeKey] = PlanChangeWasRunningValue;
                break;
            case HetznerPlanChangeMark.WasOff:
                next[PlanChangeKey] = PlanChangeWasOffValue;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mark), mark, "The marker is not a known value.");
        }

        return next;
    }
}
