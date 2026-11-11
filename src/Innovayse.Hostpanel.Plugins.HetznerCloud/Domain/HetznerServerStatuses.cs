using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>Reads the server status words of Hetzner Cloud.</summary>
public static class HetznerServerStatuses
{
    /// <summary>The word for a running server.</summary>
    public const string Running = "running";

    /// <summary>The word for a powered off server.</summary>
    public const string Off = "off";

    /// <summary>The word for a server being created.</summary>
    public const string Initializing = "initializing";

    /// <summary>The word for a server powering on.</summary>
    public const string Starting = "starting";

    /// <summary>The word for a server powering off.</summary>
    public const string Stopping = "stopping";

    /// <summary>The word for a server moving to another host.</summary>
    public const string Migrating = "migrating";

    /// <summary>The word for a server being rebuilt.</summary>
    public const string Rebuilding = "rebuilding";

    /// <summary>The word for a server being deleted.</summary>
    public const string Deleting = "deleting";

    /// <summary>Reads a status word.</summary>
    /// <param name="status">
    /// The <c>status</c> member of a server, or <see langword="null"/> when the answer had none.
    /// </param>
    /// <returns>The status; <see cref="HetznerServerStatus.Unknown"/> for a word the plugin does not know.</returns>
    public static HetznerServerStatus Parse(string? status)
    {
        return status switch
        {
            Running => HetznerServerStatus.Running,
            Off => HetznerServerStatus.Off,
            Initializing => HetznerServerStatus.Initializing,
            Starting => HetznerServerStatus.Starting,
            Stopping => HetznerServerStatus.Stopping,
            Migrating => HetznerServerStatus.Migrating,
            Rebuilding => HetznerServerStatus.Rebuilding,
            Deleting => HetznerServerStatus.Deleting,
            _ => HetznerServerStatus.Unknown,
        };
    }
}
