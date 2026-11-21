namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// The labels of the calls the plugin makes, used in log lines and exception messages instead of an address, so no
/// server id or name appears in either.
/// </summary>
public static class HetznerOperations
{
    /// <summary>Reads one server.</summary>
    public const string GetServer = "get server";

    /// <summary>Looks a server up by name.</summary>
    public const string FindServer = "find server";

    /// <summary>Reads a page of servers.</summary>
    public const string ListServers = "list servers";

    /// <summary>Reads the server types.</summary>
    public const string ListPlans = "list server types";

    /// <summary>Reads the system images.</summary>
    public const string ListImages = "list images";

    /// <summary>Creates a server.</summary>
    public const string CreateServer = "create server";

    /// <summary>Reads the metrics of a server.</summary>
    public const string ReadMetrics = "read metrics";

    /// <summary>Deletes a server.</summary>
    public const string DeleteServer = "delete server";

    /// <summary>Powers a server on.</summary>
    public const string PowerOn = "power on";

    /// <summary>Powers a server off.</summary>
    public const string PowerOff = "power off";

    /// <summary>Restarts a server.</summary>
    public const string Reboot = "reboot";

    /// <summary>Moves a server to another server type.</summary>
    public const string ChangePlan = "change server type";

    /// <summary>Reinstalls a server.</summary>
    public const string Rebuild = "rebuild";

    /// <summary>Resets the root password.</summary>
    public const string ResetPassword = "reset password";

    /// <summary>Opens a console session.</summary>
    public const string RequestConsole = "request console";

    /// <summary>Reads the snapshots of a service.</summary>
    public const string ListSnapshots = "list snapshots";

    /// <summary>Makes a snapshot of a server.</summary>
    public const string CreateSnapshot = "create snapshot";

    /// <summary>Deletes a snapshot.</summary>
    public const string DeleteSnapshot = "delete snapshot";

    /// <summary>Switches the automatic daily backup on.</summary>
    public const string EnableBackup = "enable backup";

    /// <summary>Reads an action while waiting for it.</summary>
    public const string GetAction = "get action";
}
