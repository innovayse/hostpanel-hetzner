namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

/// <summary>
/// The state of a Hetzner Cloud action, the unit of work behind every change of a server. The values start at 1.
/// </summary>
public enum HetznerActionState
{
    /// <summary>The action is still running; the plugin polls it.</summary>
    Running = 1,

    /// <summary>The action finished and the change is in place.</summary>
    Success = 2,

    /// <summary>The action ended with an error; what state the server is left in is not known.</summary>
    Error = 3,

    /// <summary>The platform reported a state the plugin does not know, or none.</summary>
    Unknown = 4,
}
