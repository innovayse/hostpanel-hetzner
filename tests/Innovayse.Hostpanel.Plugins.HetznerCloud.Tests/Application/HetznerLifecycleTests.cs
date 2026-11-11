using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>Terminate, rebuild, change plan and the root password reset.</summary>
public sealed class HetznerLifecycleTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds the terminate context of a server.</summary>
    /// <param name="reference">The reference.</param>
    /// <returns>The context.</returns>
    private static PanelTerminateContext Terminate(string? reference)
    {
        return new PanelTerminateContext(ProviderHarness.Server(), ProviderHarness.Service(reference), "cancelled");
    }

    /// <summary>A terminate really deletes the server and waits for the delete.</summary>
    [Fact]
    public async Task Terminate_ExistingServer_DeletesItAndWaits()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var result = await Harness.Provider.TerminateServerAsync(
            Terminate(server.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Empty(Harness.Cloud.Servers);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Delete, $"servers/{server.Id}"));
        Assert.Equal(1, Harness.Clock.Pauses);
    }

    /// <summary>A server the platform answers is gone, with its own not found answer, is already terminated.</summary>
    [Fact]
    public async Task Terminate_ServerThePlatformDoesNotHold_IsAlreadyApplied()
    {
        var result = await Harness.Provider.TerminateServerAsync(Terminate("424242"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
    }

    /// <summary>
    /// A 404 that is not the platform's own not found answer never counts
    /// as a deleted server, because the server would go on being billed.
    /// </summary>
    /// <param name="code">
    /// The error code of the 404, or <see langword="null"/> for a body that is not the platform's error.
    /// </param>
    [Theory]
    [InlineData(null)]
    [InlineData("route_not_found")]
    public async Task Terminate_ForeignNotFound_Throws(string? code)
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = _ => code is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("<html>not here</html>") }
            : FakeHetznerCloud.Error(HttpStatusCode.NotFound, code);

        Func<Task> call1 = () => Harness.Provider.TerminateServerAsync(
            Terminate(server.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            CancellationToken.None);
        await Assert.ThrowsAsync<HetznerApiException>(call1);

        Assert.Single(Harness.Cloud.Servers);
    }

    /// <summary>A server with delete protection stays, and the terminate is refused, never reported as gone.</summary>
    [Fact]
    public async Task Terminate_ProtectedServer_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        server.DeleteProtected = true;

        var result = await Harness.Provider.TerminateServerAsync(
            Terminate(server.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Single(Harness.Cloud.Servers);
    }

    /// <summary>A server that is locked by another action leaves the outcome unknown: the terminate throws.</summary>
    [Fact]
    public async Task Terminate_LockedServer_Throws()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        server.Locked = true;

        Func<Task> call2 = () => Harness.Provider.TerminateServerAsync(
            Terminate(server.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            CancellationToken.None);
        await Assert.ThrowsAsync<HetznerApiException>(call2);
    }

    /// <summary>
    /// A terminate whose delete action fails throws, and the repeat answers AlreadyApplied once the server is gone.
    /// </summary>
    [Fact]
    public async Task Terminate_DeleteActionFails_ThrowsAndTheRepeatIsAlreadyApplied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var reference = server.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Harness.Cloud.ActionError = "action_failed";

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.TerminateServerAsync(Terminate(reference), CancellationToken.None));
        var repeat = await Harness.Provider.TerminateServerAsync(Terminate(reference), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
    }

    /// <summary>A rebuild installs the image and answers the generated password.</summary>
    [Fact]
    public async Task Rebuild_ExistingServer_InstallsTheImageAndAnswersThePassword()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var context = ProviderHarness.On(server);

        var result = await Harness.Provider.RebuildServerAsync(
            new VirtualServerRebuildContext(
                context.Server, context.Service, "debian-12", ProviderHarness.SamplePassword),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(FakeHetznerCloud.GeneratedPassword, result.Value!.GeneratedPassword);
        Assert.Equal("debian-12", server.Image);
    }

    /// <summary>
    /// A rebuild from an image the platform does not offer is refused with ImageUnknown and erases nothing.
    /// </summary>
    [Fact]
    public async Task Rebuild_UnknownImage_IsRefusedWithImageUnknown()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var context = ProviderHarness.On(server);

        var result = await Harness.Provider.RebuildServerAsync(
            new VirtualServerRebuildContext(context.Server, context.Service, "nope-1", "x"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.ImageUnknown, result.Reason);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/rebuild"));
    }

    /// <summary>A plan change powers the server off, moves it with its disk, and powers it on again.</summary>
    [Fact]
    public async Task ChangePlan_RunningServer_EndsRunningOnTheNewPlanWithTheLargerDisk()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var context = ProviderHarness.On(server);

        var result = await Harness.Provider.ChangePlanAsync(
            new PanelChangePackageContext(context.Server, context.Service, new PanelPackage("cx32")),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal(80, server.DiskGigabytes);
        Assert.Equal("running", server.Status);
        var requests = Harness.Cloud.Requests;
        var changeType = requests.Single(request => request.Path.EndsWith("/change_type", StringComparison.Ordinal));
        Assert.Contains("\"upgrade_disk\":true", changeType.Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// A plan the platform does not offer is refused with PackageUnknown and the server is not touched.
    /// </summary>
    [Fact]
    public async Task ChangePlan_UnknownPlan_IsRefusedWithPackageUnknown()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var context = ProviderHarness.On(server);

        var result = await Harness.Provider.ChangePlanAsync(
            new PanelChangePackageContext(context.Server, context.Service, new PanelPackage("cx99")),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Equal("running", server.Status);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
    }

    /// <summary>
    /// A plan with a smaller disk is refused, because a disk cannot shrink, and the server is not touched.
    /// </summary>
    [Fact]
    public async Task ChangePlan_SmallerDisk_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142", typeName: "cx32");
        var context = ProviderHarness.On(server);

        var result = await Harness.Provider.ChangePlanAsync(
            new PanelChangePackageContext(context.Server, context.Service, new PanelPackage("cx22")),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
    }

    /// <summary>A password reset answers the generated password, since the platform cannot set a chosen one.</summary>
    [Fact]
    public async Task ResetRootPassword_RunningServer_AnswersTheGeneratedPassword()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var context = ProviderHarness.On(server);

        var result = await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(context.Server, context.Service, "Chosen-pass-1234"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(FakeHetznerCloud.GeneratedPassword, result.Value!.GeneratedPassword);
        Assert.DoesNotContain(
            "Chosen-pass-1234",
            Harness.Cloud.Requests.Last(request => request.Method == HttpMethod.Post).Body,
            StringComparison.Ordinal);
    }

    /// <summary>A password reset of a server that is off is refused.</summary>
    [Fact]
    public async Task ResetRootPassword_StoppedServer_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        var context = ProviderHarness.On(server);

        var result = await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(context.Server, context.Service, "x"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
    }
}
