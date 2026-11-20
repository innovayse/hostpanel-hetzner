namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// What the plugin asks Hetzner Cloud to create. It holds no secret: Hetzner Cloud generates the root password.
/// </summary>
/// <param name="Name">The server name the host chose; also its host name.</param>
/// <param name="PlanName">The name of the server type to size the server by.</param>
/// <param name="ImageName">The name of the system image to install.</param>
/// <param name="ServiceId">
/// The host's id of the service, recorded in a label so a retry can recognise the server.
/// </param>
/// <param name="SshPublicKey">
/// An OpenSSH public key to authorize for the root user, or <see langword="null"/> for none.
/// </param>
/// <param name="Settings">The operator's settings: the location, the firewall and the private network.</param>
public sealed record HetznerNewServer(
    string Name,
    string PlanName,
    string ImageName,
    int ServiceId,
    string? SshPublicKey,
    HetznerSettings Settings);
