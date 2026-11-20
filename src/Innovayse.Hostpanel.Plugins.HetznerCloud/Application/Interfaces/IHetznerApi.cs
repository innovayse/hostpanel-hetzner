using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;

/// <summary>
/// The calls the plugin makes to one Hetzner Cloud project. Every method returns the value, or a clear, final refusal
/// as a <see cref="HetznerResult"/>; an answer that leaves the outcome unknown (a rate limit, a locked server, a server
/// error, an action that fails or does not finish in time) is thrown as a
/// <see cref="Domain.Exceptions.HetznerApiException"/>, as is an unreachable platform. A method that starts an action
/// returns only after the action ended.
/// </summary>
public interface IHetznerApi
{
    /// <summary>Reads a server.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The server, or <c>NotFound</c> when the project holds none under the id.</returns>
    Task<HetznerResult<HetznerServer>> GetServerAsync(long id, CancellationToken ct);

    /// <summary>Finds the server that holds a name.</summary>
    /// <param name="name">The server name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The server, or <c>NotFound</c> when no server holds the name.</returns>
    Task<HetznerResult<HetznerServer>> FindServerByNameAsync(string name, CancellationToken ct);

    /// <summary>Reads one page of the servers of the project, in id order.</summary>
    /// <param name="page">The number of the page, starting at 1.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page.</returns>
    Task<HetznerResult<HetznerPage<HetznerServer>>> ListServersAsync(int page, CancellationToken ct);

    /// <summary>Lists the plans (server types) that can be ordered, every plan once.</summary>
    /// <param name="location">
    /// The name of the location the plans must be offered in, or <see langword="null"/> for every location.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The plans.</returns>
    Task<HetznerResult<IReadOnlyList<VirtualServerPlan>>> ListPlansAsync(string? location, CancellationToken ct);

    /// <summary>Finds a plan by its name.</summary>
    /// <param name="name">The plan name.</param>
    /// <param name="location">
    /// The name of the location the plan must be offered in, or <see langword="null"/> for every location.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The plan, or <c>NotFound</c> when there is no such plan to order.</returns>
    Task<HetznerResult<VirtualServerPlan>> FindPlanAsync(string name, string? location, CancellationToken ct);

    /// <summary>Lists the system images a server can be created or rebuilt from, every image once.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The images; the id of an image is its name.</returns>
    Task<HetznerResult<IReadOnlyList<VirtualServerImage>>> ListImagesAsync(CancellationToken ct);

    /// <summary>Finds a system image by its name.</summary>
    /// <param name="name">The image name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The image, or <c>NotFound</c> when there is no such image to install.</returns>
    Task<HetznerResult<VirtualServerImage>> FindImageAsync(string name, CancellationToken ct);

    /// <summary>Creates a server and waits until the platform finished creating and starting it.</summary>
    /// <param name="server">What to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The server with the root password the platform generated, or the refusal.</returns>
    Task<HetznerResult<HetznerCreatedServer>> CreateServerAsync(HetznerNewServer server, CancellationToken ct);

    /// <summary>Powers a server on and waits for it.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    Task<HetznerResult> PowerOnAsync(long id, CancellationToken ct);

    /// <summary>Powers a server off (a hard power off) and waits for it.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    Task<HetznerResult> PowerOffAsync(long id, CancellationToken ct);

    /// <summary>Restarts a server (a soft reboot) and waits for it.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    Task<HetznerResult> RebootAsync(long id, CancellationToken ct);

    /// <summary>
    /// Deletes a server and waits until it is gone. Hetzner Cloud bills a server until this succeeds.
    /// </summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success, or the refusal; <c>NotFound</c> when the project holds no such server.</returns>
    Task<HetznerResult> DeleteServerAsync(long id, CancellationToken ct);

    /// <summary>Moves a powered off server to another plan, upgrading its disk, and waits for it.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="planName">The name of the plan.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    Task<HetznerResult> ChangePlanAsync(long id, string planName, CancellationToken ct);

    /// <summary>Reinstalls a server from an image, erasing its disk, and waits for it.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="imageName">The name of the system image.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The root password the platform generated, or the refusal.</returns>
    Task<HetznerResult<HetznerRootPassword>> RebuildAsync(long id, string imageName, CancellationToken ct);

    /// <summary>Resets the root password of a running server and waits for it.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The root password the platform generated, or the refusal.</returns>
    Task<HetznerResult<HetznerRootPassword>> ResetPasswordAsync(long id, CancellationToken ct);

    /// <summary>Opens a console session.</summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The console address, a secret, or the refusal.</returns>
    Task<HetznerResult<HetznerConsole>> RequestConsoleAsync(long id, CancellationToken ct);

    /// <summary>
    /// Reads what the metrics of a server reported over the last few minutes. A platform that has no figure for the
    /// server, or a token that may not read metrics, gives readings with no figures.
    /// </summary>
    /// <param name="id">The platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The readings; a figure the platform did not report is <see langword="null"/>.</returns>
    Task<HetznerResult<HetznerReadings>> ReadReadingsAsync(long id, CancellationToken ct);
}
