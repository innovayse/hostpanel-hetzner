using System.Globalization;
using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>
/// The snapshots of a server: making one, listing, restoring and deleting, with the SDK's own contract checks, and the
/// rule that an image of another service is never touched.
/// </summary>
public sealed class HetznerSnapshotTests
{
    /// <summary>The name the host chose for the sample snapshot.</summary>
    private const string SnapshotName = "before-upgrade";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds the context of a snapshot request for a server.</summary>
    /// <param name="server">The server.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <returns>The context.</returns>
    private static VirtualServerRestorePointCreateContext Request(FakeServer server, string name = SnapshotName)
    {
        return new VirtualServerRestorePointCreateContext(
            ProviderHarness.Server(),
            ProviderHarness.Service(ProviderHarness.Reference(server)),
            name);
    }

    /// <summary>Builds the context of a request that names one snapshot.</summary>
    /// <param name="server">The server.</param>
    /// <param name="id">The id of the snapshot as the host sends it.</param>
    /// <returns>The context.</returns>
    private static VirtualServerRestorePointContext Target(FakeServer server, string id)
    {
        return new VirtualServerRestorePointContext(
            ProviderHarness.Server(),
            ProviderHarness.Service(ProviderHarness.Reference(server)),
            id);
    }

    /// <summary>Writes the id of a snapshot the way the host sends it back.</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>The decimal text of the id.</returns>
    private static string IdOf(FakeSnapshot snapshot)
    {
        return snapshot.Id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A new snapshot is requested with its name as the description and the service as a label, and is answered
    /// Pending at once, without a wait for the image.
    /// </summary>
    [Fact]
    public async Task Create_NewSnapshot_IsRequestedAndPending()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var result = await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        var call = Harness.Cloud.Requests.Single(
            request => request.Path.EndsWith("/create_image", StringComparison.Ordinal));
        using var body = JsonDocument.Parse(call.Body);
        Assert.Equal("snapshot", body.RootElement.GetProperty("type").GetString());
        Assert.Equal(SnapshotName, body.RootElement.GetProperty("description").GetString());
        Assert.Equal("42", body.RootElement.GetProperty("labels").GetProperty("hostpanel-service").GetString());
        Assert.Equal(0, Harness.Clock.Pauses);
    }

    /// <summary>A repeated request makes one snapshot, and the repeats find it.</summary>
    [Fact]
    public async Task Create_Repeated_MakesOneSnapshot()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var first = await VirtualServerContract.AssertCreateSnapshotIsIdempotentAsync(
            Harness.Provider,
            Request(server),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Single(Harness.Cloud.Snapshots);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/create_image"));
    }

    /// <summary>Once the image is ready a repeat answers AlreadyApplied and makes no second snapshot.</summary>
    [Fact]
    public async Task Create_SnapshotThatIsReady_IsAlreadyApplied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);
        Harness.Cloud.Snapshots.Values.Single().Status = "available";

        var result = await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/create_image"));
    }

    /// <summary>A snapshot under the name that cannot be used is refused, never called done.</summary>
    [Fact]
    public async Task Create_SnapshotThatIsUnusable_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.AddSnapshot(SnapshotName, status: "unavailable");

        var result = await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
    }

    /// <summary>
    /// A snapshot of another service under the same name is not this service's, so a new one is made.
    /// </summary>
    [Fact]
    public async Task Create_SameNameOfAnotherService_MakesANewSnapshot()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.AddSnapshot(SnapshotName, serviceId: 43);

        var result = await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Equal(2, Harness.Cloud.Snapshots.Count);
    }

    /// <summary>A project that allows no more images is a LimitReached refusal.</summary>
    [Fact]
    public async Task Create_ProjectAtItsLimit_IsRefusedWithLimitReached()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = request => request.Path.EndsWith("/create_image", StringComparison.Ordinal)
            ? FakeHetznerCloud.Error(HttpStatusCode.Forbidden, "resource_limit_exceeded", "limit of 99 images")
            : null;

        var result = await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.LimitReached, result.Reason);
    }

    /// <summary>A suspended server is not snapshotted.</summary>
    [Fact]
    public async Task Create_SuspendedServer_IsRefusedWithAccessDenied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        var result = await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.Empty(Harness.Cloud.Snapshots);
    }

    /// <summary>An empty name is refused before any snapshot is requested.</summary>
    [Fact]
    public async Task Create_EmptyName_IsRefusedWithoutARequestForAnImage()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var result = await Harness.Provider.CreateSnapshotAsync(Request(server, " "), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Cloud.Snapshots);
    }

    /// <summary>A server the project does not hold is NotFound for every snapshot call.</summary>
    [Fact]
    public async Task UnknownServer_IsNotFoundForEverySnapshotCall()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Servers.Remove(server.Id);

        var created = await Harness.Provider.CreateSnapshotAsync(Request(server), CancellationToken.None);
        var listed = await Harness.Provider.ListSnapshotsAsync(ProviderHarness.On(server), CancellationToken.None);
        var restored = await Harness.Provider.RestoreSnapshotAsync(Target(server, "7000"), CancellationToken.None);
        var deleted = await Harness.Provider.DeleteSnapshotAsync(Target(server, "7000"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, created.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, listed.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, restored.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, deleted.Outcome);
    }

    /// <summary>
    /// The list holds the snapshots of the service only, well formed, with the size in bytes and the time the platform
    /// made them.
    /// </summary>
    [Fact]
    public async Task List_AnswersTheSnapshotsOfTheServiceOnly()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var own = Harness.Cloud.AddSnapshot(SnapshotName);
        Harness.Cloud.AddSnapshot("foreign", serviceId: 43);
        Harness.Cloud.AddSnapshot("unlabelled", serviceId: null);

        var points = await VirtualServerContract.AssertSnapshotsAreWellFormedAsync(
            Harness.Provider,
            ProviderHarness.On(server),
            CancellationToken.None);

        var point = Assert.Single(points);
        Assert.Equal(IdOf(own), point.Id);
        Assert.Equal(SnapshotName, point.Name);
        Assert.Equal(2_684_354_560L, point.SizeBytes);
        Assert.Equal(new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.Zero), point.CreatedAt);
    }

    /// <summary>A server without snapshots has an empty list.</summary>
    [Fact]
    public async Task List_NoSnapshots_IsEmpty()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var points = await VirtualServerContract.AssertSnapshotsAreWellFormedAsync(
            Harness.Provider,
            ProviderHarness.On(server),
            CancellationToken.None);

        Assert.Empty(points);
    }

    /// <summary>
    /// The list asks for the snapshots of the service by the label, not for every image of the project.
    /// </summary>
    [Fact]
    public async Task List_AsksForTheLabelOfTheService()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        await Harness.Provider.ListSnapshotsAsync(ProviderHarness.On(server), CancellationToken.None);

        var call = Harness.Cloud.Requests.Single(request => request.Path == "/v1/images");
        Assert.Equal("snapshot", call.Query["type"]);
        Assert.Equal("hostpanel-service=42", call.Query["label_selector"]);
    }

    /// <summary>A repeated delete deletes the image once and every repeat is AlreadyApplied.</summary>
    [Fact]
    public async Task Delete_Repeated_DeletesOnce()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var snapshot = Harness.Cloud.AddSnapshot(SnapshotName);

        var first = await VirtualServerContract.AssertDeleteSnapshotIsIdempotentAsync(
            Harness.Provider,
            Target(server, IdOf(snapshot)),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Empty(Harness.Cloud.Snapshots);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Delete, $"images/{snapshot.Id}"));
    }

    /// <summary>An image of another service, or an id that is not a number, is never deleted.</summary>
    /// <param name="serviceId">The service label of the image, or <see langword="null"/> for none.</param>
    /// <param name="useNumber">Whether the request names the image by its id.</param>
    [Theory]
    [InlineData(43, true)]
    [InlineData(null, true)]
    [InlineData(42, false)]
    public async Task Delete_ImageThatIsNotTheServices_IsAlreadyAppliedAndKept(int? serviceId, bool useNumber)
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var image = Harness.Cloud.AddSnapshot(SnapshotName, serviceId);

        var result = await Harness.Provider.DeleteSnapshotAsync(
            Target(server, useNumber ? IdOf(image) : "not-a-number"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Contains(image.Id, Harness.Cloud.Snapshots.Keys);
        Assert.DoesNotContain(
            Harness.Cloud.Requests,
            request => request.Method == HttpMethod.Delete
                && request.Path.StartsWith("/v1/images/", StringComparison.Ordinal));
    }

    /// <summary>A snapshot that is gone between the list and the delete is AlreadyApplied.</summary>
    [Fact]
    public async Task Delete_ImageGoneMeanwhile_IsAlreadyApplied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var snapshot = Harness.Cloud.AddSnapshot(SnapshotName);
        Harness.Cloud.Override = request => request.Method == HttpMethod.Delete
            ? FakeHetznerCloud.Error(HttpStatusCode.NotFound, "not_found")
            : null;

        var result = await Harness.Provider.DeleteSnapshotAsync(Target(server, IdOf(snapshot)), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
    }

    /// <summary>A snapshot under delete protection is a refusal and stays.</summary>
    [Fact]
    public async Task Delete_ProtectedImage_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var snapshot = Harness.Cloud.AddSnapshot(SnapshotName);
        snapshot.DeleteProtected = true;

        var result = await Harness.Provider.DeleteSnapshotAsync(Target(server, IdOf(snapshot)), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Contains(snapshot.Id, Harness.Cloud.Snapshots.Keys);
    }

    /// <summary>A restore rebuilds the server from the image of the snapshot, by its id.</summary>
    [Fact]
    public async Task Restore_ReadySnapshot_RebuildsTheServerFromIt()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var snapshot = Harness.Cloud.AddSnapshot(SnapshotName);

        var result = await Harness.Provider.RestoreSnapshotAsync(
            Target(server, IdOf(snapshot)),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(IdOf(snapshot), server.Image);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/rebuild"));
    }

    /// <summary>
    /// A snapshot that does not exist, or belongs to another service, is NotFound and nothing is rebuilt.
    /// </summary>
    /// <param name="serviceId">The service label of the image, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(43)]
    [InlineData(null)]
    public async Task Restore_SnapshotThatIsNotTheServices_IsNotFound(int? serviceId)
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var foreign = Harness.Cloud.AddSnapshot("foreign", serviceId);

        var missing = await Harness.Provider.RestoreSnapshotAsync(Target(server, "123456"), CancellationToken.None);
        var other = await Harness.Provider.RestoreSnapshotAsync(Target(server, IdOf(foreign)), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, missing.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, other.Outcome);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/rebuild"));
    }

    /// <summary>A snapshot that is still being made is not restored.</summary>
    [Fact]
    public async Task Restore_SnapshotStillBeingMade_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var snapshot = Harness.Cloud.AddSnapshot(SnapshotName, status: "creating");

        var result = await Harness.Provider.RestoreSnapshotAsync(
            Target(server, IdOf(snapshot)),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/rebuild"));
    }

    /// <summary>A suspended server is not restored.</summary>
    [Fact]
    public async Task Restore_SuspendedServer_IsRefusedWithAccessDenied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var snapshot = Harness.Cloud.AddSnapshot(SnapshotName);
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        var result = await Harness.Provider.RestoreSnapshotAsync(
            Target(server, IdOf(snapshot)),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/rebuild"));
    }

    /// <summary>A server that is changing state is not restored: the call throws so the host retries.</summary>
    [Fact]
    public async Task Restore_ServerChangingState_Throws()
    {
        var server = Harness.Cloud.AddServer("web-0142", "initializing");
        var snapshot = Harness.Cloud.AddSnapshot(SnapshotName);

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.RestoreSnapshotAsync(Target(server, IdOf(snapshot)), CancellationToken.None));

        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/rebuild"));
    }
}
