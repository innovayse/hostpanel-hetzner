using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>Reads the status words of a Hetzner Cloud action.</summary>
public static class HetznerActionStates
{
    /// <summary>The word for an action that is still running.</summary>
    public const string Running = "running";

    /// <summary>The word for an action that finished.</summary>
    public const string Success = "success";

    /// <summary>The word for an action that failed.</summary>
    public const string Error = "error";

    /// <summary>Reads an action status word.</summary>
    /// <param name="status">
    /// The <c>status</c> member of an action, or <see langword="null"/> when the answer had none.
    /// </param>
    /// <returns>The state; <see cref="HetznerActionState.Unknown"/> for a word the plugin does not know.</returns>
    public static HetznerActionState Parse(string? status)
    {
        return status switch
        {
            Running => HetznerActionState.Running,
            Success => HetznerActionState.Success,
            Error => HetznerActionState.Error,
            _ => HetznerActionState.Unknown,
        };
    }
}
