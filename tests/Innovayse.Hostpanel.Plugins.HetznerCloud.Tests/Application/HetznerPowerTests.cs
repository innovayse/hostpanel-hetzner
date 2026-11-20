using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>Start, stop, reboot, suspend and unsuspend, and what each does to a server in each state.</summary>
public sealed class HetznerPowerTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds the suspend context of a server.</summary>
    /// <param name="server">The server.</param>
    /// <returns>The context.</returns>
    private static PanelSuspendContext Suspend(FakeServer server)
    {
        return new PanelSuspendContext(
            ProviderHarness.Server(),
            ProviderHarness.Service(ProviderHarness.Reference(server)),
            "overdue");
    }

    /// <summary>A server that is already running is a success and nothing is sent.</summary>
    [Fact]
    public async Task Start_RunningServer_IsAlreadyApplied()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var result = await Harness.Provider.StartServerAsync(ProviderHarness.On(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Single(Harness.Cloud.Requests);
    }

    /// <summary>
    /// A server in the middle of another change is not acted on: the call throws, so the host retries.
    /// </summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData("starting")]
    [InlineData("stopping")]
    [InlineData("rebuilding")]
    [InlineData("deleting")]
    [InlineData("exploding")]
    public async Task Start_ServerChangingState_Throws(string status)
    {
        var server = Harness.Cloud.AddServer("web-0142", status);

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.StartServerAsync(ProviderHarness.On(server), CancellationToken.None));
    }

    /// <summary>A reboot restarts a running server each time it is asked.</summary>
    [Fact]
    public async Task Reboot_RunningServer_RebootsEveryTime()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var first = await Harness.Provider.RebootServerAsync(ProviderHarness.On(server), CancellationToken.None);
        var second = await Harness.Provider.RebootServerAsync(ProviderHarness.On(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Succeeded, second.Outcome);
        Assert.Equal(2, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/reboot"));
    }

    /// <summary>A reboot of a server that is off is refused: it is not restarted by itself.</summary>
    [Fact]
    public async Task Reboot_StoppedServer_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");

        var result = await Harness.Provider.RebootServerAsync(ProviderHarness.On(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
    }

    /// <summary>A suspension marks the server and powers it off, marking it first.</summary>
    [Fact]
    public async Task Suspend_RunningServer_MarksItThenPowersItOff()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        server.Labels["team"] = "blue";

        var result = await Harness.Provider.SuspendServerAsync(Suspend(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("off", server.Status);
        Assert.True(await Harness.State.IsSuspendedAsync(ProviderHarness.ServiceId, CancellationToken.None));
        Assert.Equal(["hostpanel-service", "team"], server.Labels.Keys.Order().ToArray());
        Assert.Equal("blue", server.Labels["team"]);
        Assert.Equal("42", server.Labels["hostpanel-service"]);
        var changes = Harness.Cloud.Requests.Where(request => request.Method != HttpMethod.Get);
        Assert.Equal(["POST"], changes.Select(request => request.Method.Method).ToArray());
    }

    /// <summary>A server that is marked and running (an interrupted suspension) is finished by the repeat.</summary>
    [Fact]
    public async Task Suspend_MarkedButRunning_PowersItOff()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        var result = await Harness.Provider.SuspendServerAsync(Suspend(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("off", server.Status);
        var changes = Harness.Cloud.Requests.Where(request => request.Method != HttpMethod.Get);
        Assert.Equal(["POST"], changes.Select(request => request.Method.Method).ToArray());
    }

    /// <summary>Lifting a suspension removes the mark and does not power the server on.</summary>
    [Fact]
    public async Task Unsuspend_SuspendedServer_RemovesTheMarkAndKeepsItOff()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        var result = await Harness.Provider.UnsuspendServerAsync(ProviderHarness.On(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(await Harness.State.IsSuspendedAsync(ProviderHarness.ServiceId, CancellationToken.None));
        Assert.Equal("off", server.Status);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>
    /// A suspended server can be neither restarted nor changed by the client: the operations are refused with
    /// AccessDenied.
    /// </summary>
    [Fact]
    public async Task SuspendedServer_RefusesRebootPlanChangeRebuildPasswordAndConsole()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);
        var context = ProviderHarness.On(server);

        var reboot = await Harness.Provider.RebootServerAsync(context, CancellationToken.None);
        var plan = await Harness.Provider.ChangePlanAsync(
            new PanelChangePackageContext(context.Server, context.Service, new PanelPackage("cx32")),
            CancellationToken.None);
        var rebuild = await Harness.Provider.RebuildServerAsync(
            new VirtualServerRebuildContext(context.Server, context.Service, "debian-12", "x"),
            CancellationToken.None);
        var password = await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(context.Server, context.Service, "x"),
            CancellationToken.None);
        var console = await Harness.Provider.CreateConsoleSessionAsync(context, CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, reboot.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, plan.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, rebuild.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, password.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, console.Reason);
        Assert.DoesNotContain(Harness.Cloud.Requests, request => request.Method != HttpMethod.Get);
    }

    /// <summary>
    /// A server the host never got a reference for, or a reference that is not a number, is a server the platform does
    /// not hold; nothing is sent.
    /// </summary>
    /// <param name="reference">The reference.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("not-a-number")]
    [InlineData("0")]
    public async Task Operations_UnusableReference_AreNotFoundWithoutARequest(string? reference)
    {
        var context = new PanelAccountContext(ProviderHarness.Server(), ProviderHarness.Service(reference));

        var result = await Harness.Provider.StartServerAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Empty(Harness.Cloud.Requests);
    }
}
