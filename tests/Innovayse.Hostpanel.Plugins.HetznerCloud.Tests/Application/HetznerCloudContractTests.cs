using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>
/// The promises of <see cref="IVirtualServerPlugin"/> that the compiler cannot see, checked with the SDK's own
/// <see cref="VirtualServerContract"/> against the fake Hetzner Cloud.
/// </summary>
public sealed class HetznerCloudContractTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>A repeated create creates one server and answers the same reference every time.</summary>
    [Fact]
    public async Task Create_Repeated_CreatesOnceAndKeepsTheReference()
    {
        var first = await VirtualServerContract.AssertCreateIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Create(),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, "servers"));
        Assert.Single(Harness.Cloud.Servers);
        Assert.Equal(
            ProviderHarness.Reference(Harness.Cloud.Find("web-0142")!),
            first.Value!.ProvisioningRef);
    }

    /// <summary>A create that finds the server of an earlier attempt reports the root password as lost.</summary>
    [Fact]
    public async Task Create_OfAnEarlierAttempt_ReportsTheLostPassword()
    {
        Harness.Cloud.AddServer("web-0142", serviceId: ProviderHarness.ServiceId);

        var instance = await VirtualServerContract.AssertLostPasswordIsReportedAsync(
            Harness.Provider,
            ProviderHarness.Create(),
            CancellationToken.None);

        Assert.Null(instance.GeneratedPassword);
    }

    /// <summary>A repeated start starts once.</summary>
    [Fact]
    public async Task Start_Repeated_StartsOnce()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");

        var first = await VirtualServerContract.AssertStartIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.On(server),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>A repeated stop stops once.</summary>
    [Fact]
    public async Task Stop_Repeated_StopsOnce()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var first = await VirtualServerContract.AssertStopIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.On(server),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
    }

    /// <summary>A repeated suspend suspends once.</summary>
    [Fact]
    public async Task Suspend_Repeated_SuspendsOnce()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var first = await VirtualServerContract.AssertSuspendIsIdempotentAsync(
            Harness.Provider,
            new PanelSuspendContext(
                ProviderHarness.Server(),
                ProviderHarness.Service(ProviderHarness.Reference(server)),
                "overdue"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.True(await Harness.State.IsSuspendedAsync(ProviderHarness.ServiceId, CancellationToken.None));
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
    }

    /// <summary>A repeated unsuspend lifts the suspension once.</summary>
    [Fact]
    public async Task Unsuspend_Repeated_UnsuspendsOnce()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        var first = await VirtualServerContract.AssertUnsuspendIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.On(server),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.False(await Harness.State.IsSuspendedAsync(ProviderHarness.ServiceId, CancellationToken.None));
    }

    /// <summary>A repeated terminate deletes once and then answers that the server is already gone.</summary>
    [Fact]
    public async Task Terminate_Repeated_DeletesOnce()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var first = await VirtualServerContract.AssertTerminateIsIdempotentAsync(
            Harness.Provider,
            new PanelTerminateContext(
                ProviderHarness.Server(),
                ProviderHarness.Service(ProviderHarness.Reference(server)),
                "cancelled"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Empty(Harness.Cloud.Servers);
    }

    /// <summary>A repeated plan change moves the server once.</summary>
    [Fact]
    public async Task ChangePlan_Repeated_MovesOnce()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var first = await VirtualServerContract.AssertChangePlanIsIdempotentAsync(
            Harness.Provider,
            new PanelChangePackageContext(
                ProviderHarness.Server(),
                ProviderHarness.Service(ProviderHarness.Reference(server)),
                new PanelPackage("cx32")),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/change_type"));
    }

    /// <summary>
    /// Every operation answers NotFound for a server the platform does not hold, and the terminate answers
    /// AlreadyApplied.
    /// </summary>
    [Fact]
    public async Task UnknownServer_IsNotFound()
    {
        await VirtualServerContract.AssertUnknownServerIsNotFoundAsync(
            Harness.Provider,
            ProviderHarness.OnUnknown(),
            new PanelPackage("cx32"),
            "ubuntu-24.04",
            CancellationToken.None);
    }

    /// <summary>The plan and image lists are well formed: no entry without an id or a name, none twice.</summary>
    [Fact]
    public async Task Catalogue_IsWellFormed()
    {
        await VirtualServerContract.AssertCatalogIsWellFormedAsync(
            Harness.Provider,
            new VirtualServerCatalogContext(ProviderHarness.Server()),
            CancellationToken.None);
    }

    /// <summary>A suspended server is not started.</summary>
    [Fact]
    public async Task Start_SuspendedServer_IsRefusedWithAccessDenied()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        await VirtualServerContract.AssertSuspendedServerIsNotStartedAsync(
            Harness.Provider,
            ProviderHarness.On(server),
            CancellationToken.None);

        Assert.Equal("off", server.Status);
    }

    /// <summary>The usage and the console answer values for a known server.</summary>
    [Fact]
    public async Task Reads_OfAKnownServer_AnswerValues()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        await VirtualServerContract.AssertReadsAnswerValuesAsync(
            Harness.Provider,
            ProviderHarness.On(server),
            CancellationToken.None);
    }

    /// <summary>The listing, followed page by page, returns every server exactly once.</summary>
    [Fact]
    public async Task ListServers_FollowedToTheEnd_ReturnsEveryServerOnce()
    {
        const int total = 120;
        for (var index = 0; index < total; index++)
        {
            Harness.Cloud.AddServer($"srv-{index}");
        }

        var all = await VirtualServerContract.AssertListServersIsCompleteAsync(
            Harness.Provider,
            ProviderHarness.Server(),
            5,
            CancellationToken.None);

        Assert.Equal(total, all.Count);
    }

    /// <summary>The connection test answers an outcome instead of throwing, whatever the platform does.</summary>
    [Fact]
    public async Task TestConnection_AnswersInsteadOfThrowing()
    {
        var connected = await VirtualServerContract.AssertTestConnectionAnswersAsync(
            Harness.Provider,
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);
        var refused = await VirtualServerContract.AssertTestConnectionAnswersAsync(
            Harness.Provider,
            new PanelTestConnectionContext(ProviderHarness.Server("wrong-token")),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Connected, connected.Outcome);
        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, refused.Outcome);
    }
}
