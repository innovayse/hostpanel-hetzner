using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>Reads the image status words of Hetzner Cloud.</summary>
public static class HetznerImageStatuses
{
    /// <summary>The word for an image that is being made.</summary>
    public const string Creating = "creating";

    /// <summary>The word for an image that is ready.</summary>
    public const string Available = "available";

    /// <summary>The word for an image that cannot be used.</summary>
    public const string Unavailable = "unavailable";

    /// <summary>Reads a status word.</summary>
    /// <param name="status">
    /// The <c>status</c> member of an image, or <see langword="null"/> when the answer had none.
    /// </param>
    /// <returns>The status; <see cref="HetznerImageStatus.Unknown"/> for a word the plugin does not know.</returns>
    public static HetznerImageStatus Parse(string? status)
    {
        return status switch
        {
            Creating => HetznerImageStatus.Creating,
            Available => HetznerImageStatus.Available,
            Unavailable => HetznerImageStatus.Unavailable,
            _ => HetznerImageStatus.Unknown,
        };
    }
}
