using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// The one label the plugin keeps on a Hetzner Cloud server: it records which Hostpanel service created the server,
/// which is how a retried create tells its own earlier attempt from a server a stranger named the same. Every other
/// piece of state (suspended, a plan change under way) lives in the plugin's own store, because Hetzner Cloud replaces
/// all labels of a server at once and a label someone else wrote could be lost by a write of ours.
/// </summary>
public static class HetznerLabels
{
    /// <summary>The label key that holds the id of the service the server was created for.</summary>
    public const string ServiceKey = "hostpanel-service";

    /// <summary>Builds the labels a resource of the service is created with: a new server or a snapshot.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>The labels.</returns>
    public static IReadOnlyDictionary<string, string> ForService(int serviceId)
    {
        return new Dictionary<string, string> { [ServiceKey] = serviceId.ToString(CultureInfo.InvariantCulture) };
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

    /// <summary>Reads the id of the service a server was created for.</summary>
    /// <param name="labels">The labels of a server.</param>
    /// <returns>
    /// The id of the service, or <see langword="null"/> when the server carries no service label that holds a whole
    /// number (a server the plugin did not create).
    /// </returns>
    public static int? ServiceIdOf(IReadOnlyDictionary<string, string> labels)
    {
        if (labels.TryGetValue(ServiceKey, out var text)
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var serviceId))
        {
            return serviceId;
        }

        return null;
    }
}
