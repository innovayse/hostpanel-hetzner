namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

/// <summary>
/// The status Hetzner Cloud reports for a server. The values start
/// at 1; a status the plugin does not know is <see cref="Unknown"/>.
/// </summary>
public enum HetznerServerStatus
{
    /// <summary>The server is running.</summary>
    Running = 1,

    /// <summary>The server is powered off.</summary>
    Off = 2,

    /// <summary>The server is being created.</summary>
    Initializing = 3,

    /// <summary>The server is powering on.</summary>
    Starting = 4,

    /// <summary>The server is powering off.</summary>
    Stopping = 5,

    /// <summary>The server is moving to another host.</summary>
    Migrating = 6,

    /// <summary>The server is being rebuilt from an image.</summary>
    Rebuilding = 7,

    /// <summary>The server is being deleted.</summary>
    Deleting = 8,

    /// <summary>The platform reported a status the plugin does not know, or none.</summary>
    Unknown = 9,
}
