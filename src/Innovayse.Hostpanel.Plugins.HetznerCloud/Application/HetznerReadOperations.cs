using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application;

/// <summary>
/// The reads: usage, console, the plan and image lists, the server listing and the connection test. None of them
/// changes a server, except that a console request opens a session, so a repeat is safe.
/// </summary>
internal sealed class HetznerReadOperations
{
    /// <summary>The clock the usage figures are stamped with.</summary>
    private readonly TimeProvider _time;

    /// <summary>Initializes the operations.</summary>
    /// <param name="time">The clock the usage figures are stamped with.</param>
    public HetznerReadOperations(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>
    /// Reads the figures the platform reports for a server: the power state, the memory and disk the plan gives, and
    /// the outgoing traffic of the current period with the amount the plan includes. The platform reports no memory or
    /// disk in use and the processor load comes from a separate metrics call the plugin does not make, so those figures
    /// are absent.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The figures, or <c>NotFound</c>.</returns>
    public async Task<ValueResult<VirtualServerUsage, PanelRefusalReason>> UsageAsync(
        IHetznerApi api,
        PanelService service,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ValueFor<VirtualServerUsage>(missing);
        }

        var server = loaded.Value;
        var usage = new VirtualServerUsage(
            server.PowerState,
            null,
            null,
            server.MemoryBytes,
            null,
            server.DiskBytes,
            server.OutgoingTrafficBytes,
            server.IncludedTrafficBytes,
            _time.GetUtcNow());
        return ValueResult<VirtualServerUsage, PanelRefusalReason>.Done(usage);
    }

    /// <summary>Opens a console session on a server that is not suspended.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The console address, which is a secret, <c>AccessDenied</c> for a suspended server, or <c>NotFound</c>.
    /// </returns>
    public async Task<ValueResult<VirtualServerConsole, PanelRefusalReason>> ConsoleAsync(
        IHetznerApi api,
        PanelService service,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ValueFor<VirtualServerConsole>(missing);
        }

        var server = loaded.Value;
        if (server.IsSuspended)
        {
            return HetznerServerAccess.AccessDenied<VirtualServerConsole>();
        }

        var console = await api.RequestConsoleAsync(server.Id, ct);
        if (console.Failure is { } failure)
        {
            return HetznerServerAccess.ValueFor<VirtualServerConsole>(failure);
        }

        var session = new VirtualServerConsole(console.Value.Url, null);
        return ValueResult<VirtualServerConsole, PanelRefusalReason>.Done(session);
    }

    /// <summary>Lists the system images.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every image once, or a refusal.</returns>
    public async Task<ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>> ListImagesAsync(
        IHetznerApi api,
        CancellationToken ct)
    {
        var images = await api.ListImagesAsync(ct);
        if (images.Failure is { } failure)
        {
            return ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>.Refused(
                HetznerServerAccess.ToRefusal(failure));
        }

        return ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>.Done(images.Value);
    }

    /// <summary>Lists the plans.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every plan once, or a refusal.</returns>
    public async Task<ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>> ListPlansAsync(
        IHetznerApi api,
        CancellationToken ct)
    {
        var plans = await api.ListPlansAsync(ct);
        if (plans.Failure is { } failure)
        {
            return ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>.Refused(
                HetznerServerAccess.ToRefusal(failure));
        }

        return ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>.Done(plans.Value);
    }

    /// <summary>
    /// Lists one page of the servers of the project, oldest first. The cursor is the number of the next page, so a
    /// listing that follows the cursors to the end sees every server that exists throughout the listing exactly once; a
    /// server deleted while the listing runs can make the following one move up a page and be missed.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="cursor">The cursor of the previous page, or <see langword="null"/> for the first page.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page, or a refusal.</returns>
    /// <exception cref="ArgumentException"><paramref name="cursor"/> is not one this plugin issued.</exception>
    public async Task<PanelAccountListResult> ListServersAsync(IHetznerApi api, string? cursor, CancellationToken ct)
    {
        if (!TryReadPage(cursor, out var page))
        {
            throw new ArgumentException("The cursor is not one this plugin issued.", nameof(cursor));
        }

        var listed = await api.ListServersAsync(page, ct);
        if (listed.Failure is { } failure)
        {
            return PanelAccountListResult.Refused(HetznerServerAccess.ToRefusal(failure));
        }

        var accounts = listed.Value.Items
            .Select(server => new PanelAccount(
                server.Reference,
                server.Name,
                server.IsSuspended ? PanelAccountStatus.Suspended : PanelAccountStatus.Active,
                server.PlanName,
                null))
            .ToList();
        return PanelAccountListResult.Page(accounts, listed.Value.NextPage?.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Checks that the token is accepted by reading one page of servers. It never throws for a platform that cannot be
    /// reached: that is the answer it exists to give. Hetzner Cloud reports no version, so none is returned.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Connected</c> with the number of servers, <c>AuthenticationFailed</c> when the token is refused,
    /// <c>Unreachable</c> otherwise.
    /// </returns>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(IHetznerApi api, CancellationToken ct)
    {
        try
        {
            var listed = await api.ListServersAsync(HetznerPaging.FirstPage, ct);
            if (listed.Failure is null)
            {
                return PanelConnectionTestResult.Connected(null, listed.Value.TotalEntries);
            }

            var outcome = listed.Failure == HetznerFailure.AccessDenied
                ? PanelConnectionOutcome.AuthenticationFailed
                : PanelConnectionOutcome.Unreachable;
            return PanelConnectionTestResult.Failed(outcome);
        }
        catch (Exception exception) when (CannotBeReached(exception, ct))
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.Unreachable);
        }
    }

    /// <summary>Reads the cursor of a listing: the number of the page to read next.</summary>
    /// <param name="cursor">The cursor of the previous page, or <see langword="null"/> for the first page.</param>
    /// <param name="page">The page to read.</param>
    /// <returns><see langword="true"/> when the cursor is empty or one this plugin issued.</returns>
    private static bool TryReadPage(string? cursor, out int page)
    {
        page = HetznerPaging.FirstPage;
        if (cursor is null)
        {
            return true;
        }

        var parsed = int.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out page);
        return parsed && page >= HetznerPaging.FirstPage;
    }

    /// <summary>
    /// Tells whether an exception means the platform could not be reached, as opposed to a cancelled call.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="ct">The token of the call.</param>
    /// <returns>
    /// <see langword="true"/> for a failed connection or an unusable answer while the call was not cancelled.
    /// </returns>
    private static bool CannotBeReached(Exception exception, CancellationToken ct)
    {
        var unreachable = exception is HttpRequestException or HetznerApiException or OperationCanceledException;
        return unreachable && !ct.IsCancellationRequested;
    }
}
