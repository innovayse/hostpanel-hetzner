using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// The paths of the Hetzner Cloud API below its version segment, and the names of the server actions.
/// </summary>
public static class HetznerPaths
{
    /// <summary>The version segment every path starts with.</summary>
    public const string Version = "v1";

    /// <summary>The collection of servers.</summary>
    public const string Servers = "servers";

    /// <summary>The collection of server types, which the host calls plans.</summary>
    public const string ServerTypes = "server_types";

    /// <summary>The collection of images.</summary>
    public const string Images = "images";

    /// <summary>The metrics of one server.</summary>
    public const string Metrics = "metrics";

    /// <summary>The action that powers a server on.</summary>
    public const string PowerOn = "poweron";

    /// <summary>The action that powers a server off, hard.</summary>
    public const string PowerOff = "poweroff";

    /// <summary>The action that restarts a server, soft.</summary>
    public const string Reboot = "reboot";

    /// <summary>The action that reinstalls a server.</summary>
    public const string Rebuild = "rebuild";

    /// <summary>The action that moves a server to another server type.</summary>
    public const string ChangeType = "change_type";

    /// <summary>The action that resets the root password.</summary>
    public const string ResetPassword = "reset_password";

    /// <summary>The action that opens a console session.</summary>
    public const string RequestConsole = "request_console";

    /// <summary>The action that makes an image of a server.</summary>
    public const string CreateImage = "create_image";

    /// <summary>The action that switches the automatic daily backup on.</summary>
    public const string EnableBackup = "enable_backup";

    /// <summary>The collection of actions.</summary>
    private const string Actions = "actions";

    /// <summary>Builds the path of one server.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <returns>The path.</returns>
    public static string Server(long id)
    {
        return $"{Servers}/{id.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>Builds the path of one image.</summary>
    /// <param name="id">The platform's id of the image.</param>
    /// <returns>The path.</returns>
    public static string Image(long id)
    {
        return $"{Images}/{id.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>Builds the path of the metrics of one server.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <returns>The path.</returns>
    public static string ServerMetrics(long id)
    {
        return $"{Server(id)}/{Metrics}";
    }

    /// <summary>Builds the path of an action on one server.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="action">The name of the action, one of the constants of this class.</param>
    /// <returns>The path.</returns>
    public static string ServerAction(long id, string action)
    {
        return $"{Server(id)}/{Actions}/{action}";
    }

    /// <summary>Builds the path of one action, the unit of work behind a change.</summary>
    /// <param name="id">The platform's id of the action.</param>
    /// <returns>The path.</returns>
    public static string Action(long id)
    {
        return $"{Actions}/{id.ToString(CultureInfo.InvariantCulture)}";
    }
}
