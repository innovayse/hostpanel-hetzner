namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>A server Hetzner Cloud created, with the root password it generated.</summary>
/// <param name="Server">The server as the create answered it.</param>
/// <param name="RootPassword">The generated root password; a secret that prints masked.</param>
public sealed record HetznerCreatedServer(HetznerServer Server, HetznerRootPassword RootPassword);
