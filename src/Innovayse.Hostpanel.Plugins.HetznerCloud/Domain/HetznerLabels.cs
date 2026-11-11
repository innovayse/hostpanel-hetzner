using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// The two labels the plugin keeps on a Hetzner Cloud server. The first records which Hostpanel service created the
/// server, which is how a retried create tells its own earlier attempt from a server a stranger named the same. The
/// second records that the host suspended the server, because Hetzner Cloud has no suspension of its own.
/// </summary>
public static class HetznerLabels
{
    /// <summary>The label key that holds the id of the service the server was created for.</summary>
    public const string ServiceKey = "hostpanel-service";

    /// <summary>The label key that marks a suspended server.</summary>
    public const string SuspendedKey = "hostpanel-suspended";

    /// <summary>The value of <see cref="SuspendedKey"/> on a suspended server.</summary>
    public const string SuspendedValue = "true";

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

    /// <summary>
    /// Builds the full label set after a suspension or its lifting. Hetzner Cloud replaces
    /// all labels of a server at once, so every other label the server carries is kept.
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
}
