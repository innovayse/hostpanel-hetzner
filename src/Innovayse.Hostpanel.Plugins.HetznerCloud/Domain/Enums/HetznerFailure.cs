namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

/// <summary>
/// The final answers of Hetzner Cloud that the plugin turns into an outcome instead of
/// an exception. Every other answer (a rate limit, a locked server, a server error, an
/// unknown code) leaves the result unknown and is thrown. The values start at 1.
/// </summary>
public enum HetznerFailure
{
    /// <summary>The platform has no such resource: it answered 404 with its <c>not_found</c> code.</summary>
    NotFound = 1,

    /// <summary>
    /// The token is invalid or may not do this: HTTP 401 <c>unauthorized</c> or 403 <c>forbidden</c>.
    /// </summary>
    AccessDenied = 2,

    /// <summary>The project is at a resource limit.</summary>
    LimitReached = 3,

    /// <summary>A server already holds the name.</summary>
    NameTaken = 4,

    /// <summary>The resource is protected against the change, for example a server with delete protection.</summary>
    Protected = 5,
}
