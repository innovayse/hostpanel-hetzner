using System.Globalization;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>
/// Calls one Hetzner Cloud project over the client the host's transport provides. Reads are GET; every change is a
/// POST or DELETE with a JSON body, so no secret is ever in an address. A call that starts an action returns only
/// after the action ended; a clear, final refusal is a failed result, and any other unexpected answer is thrown (see
/// <see cref="HetznerSender"/> and <see cref="HetznerActionWaiter"/>).
/// </summary>
internal sealed class HetznerApiClient : IHetznerApi
{
    /// <summary>Sends the calls.</summary>
    private readonly HetznerSender _sender;

    /// <summary>Waits for the actions the calls start.</summary>
    private readonly HetznerActionWaiter _waiter;

    /// <summary>The clock the window of a metrics read ends on.</summary>
    private readonly TimeProvider _time;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the API answers and the token to sign with.</param>
    /// <param name="time">The clock the deadline of a call and the waits for an action are measured on.</param>
    /// <param name="logger">Structured logger.</param>
    public HetznerApiClient(HttpClient http, HetznerEndpoint endpoint, TimeProvider time, ILogger logger)
    {
        _time = time;
        _sender = new HetznerSender(http, endpoint, time, logger);
        _waiter = new HetznerActionWaiter(_sender, time);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<HetznerServer>> GetServerAsync(long id, CancellationToken ct)
    {
        var call = HetznerCall.Get(HetznerOperations.GetServer, HetznerPaths.Server(id), []);
        var reply = await _sender.SendAsync<HetznerServerEnvelopeWire>(call, ct);
        if (reply.Failure is { } failure)
        {
            return HetznerResult<HetznerServer>.Fail(failure);
        }

        return HetznerResult<HetznerServer>.Accept(HetznerWireMapper.ToServer(reply.Value.Server));
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<HetznerServer>> FindServerByNameAsync(string name, CancellationToken ct)
    {
        var filter = new List<KeyValuePair<string, string>> { Pair(HetznerQuery.Name, name) };
        var call = HetznerCall.Get(HetznerOperations.FindServer, HetznerPaths.Servers, filter);
        var reply = await _sender.SendAsync<HetznerServersWire>(call, ct);
        if (reply.Failure is { } failure)
        {
            return HetznerResult<HetznerServer>.Fail(failure);
        }

        var servers = HetznerWireMapper.ToServerPage(reply.Value).Items;
        var found = servers.FirstOrDefault(server => server.Name == name);
        if (found is null)
        {
            return HetznerResult<HetznerServer>.Fail(HetznerFailure.NotFound);
        }

        return HetznerResult<HetznerServer>.Accept(found);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<HetznerPage<HetznerServer>>> ListServersAsync(int page, CancellationToken ct)
    {
        var call = HetznerCall.Get(
            HetznerOperations.ListServers,
            HetznerPaths.Servers,
            [.. PageQuery(page), Pair(HetznerQuery.Sort, HetznerQuery.SortByIdAscending)]);
        var reply = await _sender.SendAsync<HetznerServersWire>(call, ct);
        return reply.Failure is { } failure
            ? HetznerResult<HetznerPage<HetznerServer>>.Fail(failure)
            : HetznerResult<HetznerPage<HetznerServer>>.Accept(HetznerWireMapper.ToServerPage(reply.Value));
    }

    /// <inheritdoc/>
    public Task<HetznerResult<IReadOnlyList<VirtualServerPlan>>> ListPlansAsync(string? location, CancellationToken ct)
    {
        return ReadAllAsync<HetznerServerTypesWire, VirtualServerPlan>(
            HetznerOperations.ListPlans,
            HetznerPaths.ServerTypes,
            [],
            wire => HetznerWireMapper.ToPlanPage(wire, location),
            ct);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<VirtualServerPlan>> FindPlanAsync(
        string name,
        string? location,
        CancellationToken ct)
    {
        var plans = await ReadAllAsync<HetznerServerTypesWire, VirtualServerPlan>(
            HetznerOperations.ListPlans,
            HetznerPaths.ServerTypes,
            [Pair(HetznerQuery.Name, name)],
            wire => HetznerWireMapper.ToPlanPage(wire, location),
            ct);
        return PickOne(plans, plan => plan.Name == name);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<IReadOnlyList<VirtualServerImage>>> ListImagesAsync(CancellationToken ct)
    {
        var images = await ReadAllAsync<HetznerImagesWire, VirtualServerImage>(
            HetznerOperations.ListImages,
            HetznerPaths.Images,
            SystemImages(),
            HetznerWireMapper.ToImagePage,
            ct);
        if (images.Failure is { } failure)
        {
            return HetznerResult<IReadOnlyList<VirtualServerImage>>.Fail(failure);
        }

        var distinct = images.Value.DistinctBy(image => image.Id).ToList();
        return HetznerResult<IReadOnlyList<VirtualServerImage>>.Accept(distinct);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<VirtualServerImage>> FindImageAsync(string name, CancellationToken ct)
    {
        var images = await ReadAllAsync<HetznerImagesWire, VirtualServerImage>(
            HetznerOperations.ListImages,
            HetznerPaths.Images,
            [.. SystemImages(), Pair(HetznerQuery.Name, name)],
            HetznerWireMapper.ToImagePage,
            ct);
        return PickOne(images, image => image.Id == name);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<HetznerCreatedServer>> CreateServerAsync(
        HetznerNewServer server,
        CancellationToken ct)
    {
        var userData = server.SshPublicKey is null ? null : HetznerUserData.AuthorizeRootKey(server.SshPublicKey);
        var body = new HetznerCreateServerWire(
            server.Name,
            server.PlanName,
            server.ImageName,
            HetznerLabels.ForService(server.ServiceId),
            StartAfterCreate: true,
            userData,
            server.Settings.Location,
            server.Settings.FirewallId is { } firewall ? new[] { new HetznerFirewallWire(firewall) } : null,
            server.Settings.NetworkId is { } network ? new[] { network } : null);
        var call = HetznerCall.Post(HetznerOperations.CreateServer, HetznerPaths.Servers, body);
        var reply = await _sender.SendAsync<HetznerCommandReplyWire>(call, ct);
        if (reply.Failure is { } failure)
        {
            return HetznerResult<HetznerCreatedServer>.Fail(failure);
        }

        var created = HetznerWireMapper.ToServer(reply.Value.Server);
        await WaitForAsync(HetznerOperations.CreateServer, reply.Value, ct);
        foreach (var next in reply.Value.NextActions ?? [])
        {
            await _waiter.WaitAsync(next, ct);
        }

        var password = new HetznerRootPassword(reply.Value.RootPassword);
        return HetznerResult<HetznerCreatedServer>.Accept(new HetznerCreatedServer(created, password));
    }

    /// <inheritdoc/>
    public Task<HetznerResult> PowerOnAsync(long id, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.PowerOn);
        return RunAsync(HetznerCall.Post(HetznerOperations.PowerOn, path, null), ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult> PowerOffAsync(long id, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.PowerOff);
        return RunAsync(HetznerCall.Post(HetznerOperations.PowerOff, path, null), ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult> RebootAsync(long id, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.Reboot);
        return RunAsync(HetznerCall.Post(HetznerOperations.Reboot, path, null), ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult> DeleteServerAsync(long id, CancellationToken ct)
    {
        return RunAsync(HetznerCall.Delete(HetznerOperations.DeleteServer, HetznerPaths.Server(id)), ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult> ChangePlanAsync(long id, string planName, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.ChangeType);
        var body = new HetznerChangeTypeWire(planName, UpgradeDisk: true);
        return RunAsync(HetznerCall.Post(HetznerOperations.ChangePlan, path, body), ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult<HetznerRootPassword>> RebuildAsync(long id, string imageName, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.Rebuild);
        var call = HetznerCall.Post(HetznerOperations.Rebuild, path, new HetznerRebuildWire(imageName));
        return RunForPasswordAsync(call, ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult<HetznerRootPassword>> ResetPasswordAsync(long id, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.ResetPassword);
        return RunForPasswordAsync(HetznerCall.Post(HetznerOperations.ResetPassword, path, null), ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult<IReadOnlyList<HetznerSnapshot>>> ListSnapshotsAsync(int serviceId, CancellationToken ct)
    {
        var selector = $"{HetznerLabels.ServiceKey}={serviceId.ToString(CultureInfo.InvariantCulture)}";
        return ReadAllAsync<HetznerImagesWire, HetznerSnapshot>(
            HetznerOperations.ListSnapshots,
            HetznerPaths.Images,
            [Pair(HetznerQuery.Type, HetznerQuery.TypeSnapshot), Pair(HetznerQuery.LabelSelector, selector)],
            HetznerWireMapper.ToSnapshotPage,
            ct);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult> CreateSnapshotAsync(
        long serverId,
        string name,
        int serviceId,
        CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(serverId, HetznerPaths.CreateImage);
        var body = new HetznerCreateImageWire(HetznerQuery.TypeSnapshot, name, HetznerLabels.ForService(serviceId));
        var reply = await _sender.SendAsync<HetznerCommandReplyWire>(
            HetznerCall.Post(HetznerOperations.CreateSnapshot, path, body),
            ct);
        return reply.Failure is { } failure ? HetznerResult.Fail(failure) : HetznerResult.Accept();
    }

    /// <inheritdoc/>
    public Task<HetznerResult> DeleteSnapshotAsync(long imageId, CancellationToken ct)
    {
        var call = HetznerCall.Delete(HetznerOperations.DeleteSnapshot, HetznerPaths.Image(imageId));
        return _sender.SendWithoutAnswerAsync(call, ct);
    }

    /// <inheritdoc/>
    public Task<HetznerResult> EnableBackupAsync(long id, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.EnableBackup);
        return RunAsync(HetznerCall.Post(HetznerOperations.EnableBackup, path, null), ct);
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<HetznerConsole>> RequestConsoleAsync(long id, CancellationToken ct)
    {
        var path = HetznerPaths.ServerAction(id, HetznerPaths.RequestConsole);
        var call = HetznerCall.Post(HetznerOperations.RequestConsole, path, null);
        var reply = await _sender.SendAsync<HetznerCommandReplyWire>(call, ct);
        return reply.Failure is { } failure
            ? HetznerResult<HetznerConsole>.Fail(failure)
            : HetznerResult<HetznerConsole>.Accept(HetznerWireMapper.ToConsole(reply.Value));
    }

    /// <inheritdoc/>
    public async Task<HetznerResult<HetznerReadings>> ReadReadingsAsync(long id, CancellationToken ct)
    {
        var end = _time.GetUtcNow();
        var window = new[]
        {
            Pair(HetznerQuery.Type, HetznerQuery.TypeCpu),
            Pair(HetznerQuery.Start, IsoTime(end - HetznerPolling.MetricsWindow)),
            Pair(HetznerQuery.End, IsoTime(end)),
        };
        var call = HetznerCall.Get(HetznerOperations.ReadMetrics, HetznerPaths.ServerMetrics(id), window);
        try
        {
            var reply = await _sender.SendAsync<HetznerMetricsReplyWire>(call, ct);
            return HetznerResult<HetznerReadings>.Accept(
                reply.Failure is null ? HetznerWireMapper.ToReadings(reply.Value) : HetznerReadings.FromCpu(null));
        }
        catch (HetznerApiException exception) when (exception.Problem == HetznerApiProblem.Unexpected)
        {
            // A refusal the platform words in a way the plugin does not classify (an input it cannot process for a
            // server without metrics) means no figure, not a failed usage read; every answer that leaves the outcome
            // unknown (a rate limit, a lock, a server error) is still thrown.
            return HetznerResult<HetznerReadings>.Accept(HetznerReadings.FromCpu(null));
        }
    }

    /// <summary>Writes a time the way the platform reads it in a query: ISO 8601, in UTC, to the second.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The text.</returns>
    private static string IsoTime(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>Builds one query argument.</summary>
    /// <param name="name">The argument name.</param>
    /// <param name="value">The argument value in clear text.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Pair(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>Builds the arguments that ask for one page of the full size.</summary>
    /// <param name="page">The number of the page.</param>
    /// <returns>The arguments.</returns>
    private static List<KeyValuePair<string, string>> PageQuery(int page)
    {
        return
        [
            Pair(HetznerQuery.Page, page.ToString(CultureInfo.InvariantCulture)),
            Pair(HetznerQuery.PerPage, HetznerPaging.PageSize.ToString(CultureInfo.InvariantCulture)),
        ];
    }

    /// <summary>Builds the arguments that limit an image list to the system images that can be installed.</summary>
    /// <returns>The arguments.</returns>
    private static List<KeyValuePair<string, string>> SystemImages()
    {
        return
        [
            Pair(HetznerQuery.Type, HetznerQuery.TypeSystem),
            Pair(HetznerQuery.Status, HetznerQuery.StatusAvailable),
        ];
    }

    /// <summary>Picks the one item a lookup by name is after out of a list answer.</summary>
    /// <typeparam name="T">The kind of item.</typeparam>
    /// <param name="list">The answer to the list call.</param>
    /// <param name="match">Tells whether an item is the one wanted.</param>
    /// <returns>The item, <c>NotFound</c> when the list holds none, or the list's own refusal.</returns>
    private static HetznerResult<T> PickOne<T>(HetznerResult<IReadOnlyList<T>> list, Func<T, bool> match)
        where T : class
    {
        if (list.Failure is { } failure)
        {
            return HetznerResult<T>.Fail(failure);
        }

        var found = list.Value.FirstOrDefault(match);
        return found is null ? HetznerResult<T>.Fail(HetznerFailure.NotFound) : HetznerResult<T>.Accept(found);
    }

    /// <summary>
    /// Reads every page of a list, following the platform's own page numbers, for at most
    /// <see cref="HetznerPaging.MaxPages"/> pages.
    /// </summary>
    /// <typeparam name="TWire">The shape of one page answer.</typeparam>
    /// <typeparam name="TItem">The kind of item the list holds.</typeparam>
    /// <param name="operation">The label of the call.</param>
    /// <param name="path">The path of the list.</param>
    /// <param name="filter">The arguments that narrow the list.</param>
    /// <param name="read">Maps a page answer to its items and the number of the next page.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every item.</returns>
    /// <exception cref="HetznerApiException">
    /// The list goes on for more than <see cref="HetznerPaging.MaxPages"/> pages, or the next page does not move
    /// forward.
    /// </exception>
    private async Task<HetznerResult<IReadOnlyList<TItem>>> ReadAllAsync<TWire, TItem>(
        string operation,
        string path,
        IReadOnlyList<KeyValuePair<string, string>> filter,
        Func<TWire, HetznerPage<TItem>> read,
        CancellationToken ct)
        where TWire : class
        where TItem : class
    {
        var items = new List<TItem>();
        var page = HetznerPaging.FirstPage;
        while (true)
        {
            var call = HetznerCall.Get(operation, path, [.. filter, .. PageQuery(page)]);
            var reply = await _sender.SendAsync<TWire>(call, ct);
            if (reply.Failure is { } failure)
            {
                return HetznerResult<IReadOnlyList<TItem>>.Fail(failure);
            }

            var current = read(reply.Value);
            items.AddRange(current.Items);
            if (current.NextPage is not { } next)
            {
                return HetznerResult<IReadOnlyList<TItem>>.Accept(items);
            }

            if (next <= page || page >= HetznerPaging.MaxPages)
            {
                throw new HetznerApiException(HetznerApiProblem.InvalidAnswer, operation, "the list does not end");
            }

            page = next;
        }
    }

    /// <summary>Sends a call that starts an action and waits for the action.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    /// <exception cref="HetznerApiException">The answer holds no action, or the action did not succeed.</exception>
    private async Task<HetznerResult> RunAsync(HetznerCall call, CancellationToken ct)
    {
        var reply = await _sender.SendAsync<HetznerCommandReplyWire>(call, ct);
        if (reply.Failure is { } failure)
        {
            return HetznerResult.Fail(failure);
        }

        await WaitForAsync(call.Operation, reply.Value, ct);
        return HetznerResult.Accept();
    }

    /// <summary>
    /// Sends a call that starts an action and answers a generated root password, and waits for the action.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The generated password, or the refusal.</returns>
    /// <exception cref="HetznerApiException">The answer holds no action, or the action did not succeed.</exception>
    private async Task<HetznerResult<HetznerRootPassword>> RunForPasswordAsync(HetznerCall call, CancellationToken ct)
    {
        var reply = await _sender.SendAsync<HetznerCommandReplyWire>(call, ct);
        if (reply.Failure is { } failure)
        {
            return HetznerResult<HetznerRootPassword>.Fail(failure);
        }

        await WaitForAsync(call.Operation, reply.Value, ct);
        return HetznerResult<HetznerRootPassword>.Accept(new HetznerRootPassword(reply.Value.RootPassword));
    }

    /// <summary>Waits for the action an answer holds.</summary>
    /// <param name="operation">The label of the call, for the exception.</param>
    /// <param name="reply">The answer that should hold the action.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the action succeeded.</returns>
    /// <exception cref="HetznerApiException">The answer holds no action, or the action did not succeed.</exception>
    private async Task WaitForAsync(string operation, HetznerCommandReplyWire reply, CancellationToken ct)
    {
        var action = reply.Action
            ?? throw new HetznerApiException(HetznerApiProblem.InvalidAnswer, operation, "the answer holds no action");
        await _waiter.WaitAsync(action, ct);
    }
}
