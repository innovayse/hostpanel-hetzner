namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

/// <summary>
/// The status Hetzner Cloud reports for an image. The values start at 1; a status the plugin does not know is
/// <see cref="Unknown"/>.
/// </summary>
public enum HetznerImageStatus
{
    /// <summary>The image is being made and cannot be used yet.</summary>
    Creating = 1,

    /// <summary>The image is ready to be used.</summary>
    Available = 2,

    /// <summary>The image exists but cannot be used.</summary>
    Unavailable = 3,

    /// <summary>The platform reported a status the plugin does not know, or none.</summary>
    Unknown = 4,
}
