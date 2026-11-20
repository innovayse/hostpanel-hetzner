using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>Terminate, rebuild, change plan and the root password reset.</summary>
public sealed class HetznerLifecycleTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Reads the resume marker of the plan change of the sample service.</summary>
    /// <returns>What the marker says.</returns>
    private Task<HetznerPlanChangeMark> MarkAsync()
    {
        return Harness.State.PlanChangeOfAsync(ProviderHarness.ServiceId, CancellationToken.None);
    }

    /// <summary>Builds the plan change of a server.</summary>
    /// <param name="server">The server.</param>
    /// <param name="plan">The name of the plan to move to.</param>
    /// <returns>The context.</returns>
    private static PanelChangePackageContext ChangeTo(FakeServer server, string plan)
    {
        var context = ProviderHarness.On(server);
        return new PanelChangePackageContext(context.Server, context.Service, new PanelPackage(plan));
    }

    /// <summary>Makes the platform answer a server error to the next action of one kind, and nothing else.</summary>
    /// <param name="action">The name of the action, such as <c>change_type</c>.</param>
    private void FailOnce(string action)
    {
        var failed = false;
        Harness.Cloud.Override = request =>
        {
            if (failed || !request.Path.EndsWith("/" + action, StringComparison.Ordinal))
            {
                return null;
            }

            failed = true;
            return FakeHetznerCloud.Error(HttpStatusCode.InternalServerError, "server_error");
        };
    }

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
            Terminate(ProviderHarness.Reference(server)),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Empty(Harness.Cloud.Servers);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Delete, $"servers/{server.Id}"));
        Assert.Equal(1, Harness.Clock.Pauses);
    }

    /// <summary>A deleted server leaves no mark of its service in the plugin store.</summary>
    [Fact]
    public async Task Terminate_ExistingServer_ClearsTheMarksOfTheService()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);
        await Harness.State.SetPlanChangeAsync(
            ProviderHarness.ServiceId,
            HetznerPlanChangeMark.WasRunning,
            CancellationToken.None);

        await Harness.Provider.TerminateServerAsync(
            Terminate(ProviderHarness.Reference(server)),
            CancellationToken.None);

        Assert.False(await Harness.State.IsSuspendedAsync(ProviderHarness.ServiceId, CancellationToken.None));
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
    }

    /// <summary>A server the platform no longer holds also leaves no mark of its service behind.</summary>
    [Fact]
    public async Task Terminate_ServerThePlatformDoesNotHold_ClearsTheMarksOfTheService()
    {
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);
        await Harness.State.SetPlanChangeAsync(
            ProviderHarness.ServiceId,
            HetznerPlanChangeMark.WasOff,
            CancellationToken.None);

        await Harness.Provider.TerminateServerAsync(Terminate("424242"), CancellationToken.None);

        Assert.False(await Harness.State.IsSuspendedAsync(ProviderHarness.ServiceId, CancellationToken.None));
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
    }

    /// <summary>A server the platform answers is gone, with its own not found answer, is already terminated.</summary>
    [Fact]
    public async Task Terminate_ServerThePlatformDoesNotHold_IsAlreadyApplied()
    {
        var result = await Harness.Provider.TerminateServerAsync(Terminate("424242"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
    }

    /// <summary>
    /// A 404 that is not the platform's own not found answer never counts as a deleted server, because the server would
    /// go on being billed.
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

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.TerminateServerAsync(
                Terminate(ProviderHarness.Reference(server)),
                CancellationToken.None));

        Assert.Single(Harness.Cloud.Servers);
    }

    /// <summary>
    /// A not found answer of another host, as a redirect can bring, never makes a terminate AlreadyApplied: the server
    /// would go on being billed.
    /// </summary>
    [Fact]
    public async Task Terminate_NotFoundFromAnotherHost_ThrowsAndIsNeverAlreadyApplied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = _ =>
        {
            var answer = FakeHetznerCloud.Error(HttpStatusCode.NotFound, HetznerErrors.NotFoundCode);
            answer.RequestMessage = new HttpRequestMessage(
                HttpMethod.Delete,
                "https://other.example.test/v1/servers/1");
            return answer;
        };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.TerminateServerAsync(
                Terminate(ProviderHarness.Reference(server)),
                CancellationToken.None));

        Assert.Equal(HetznerApiProblem.ForeignAddress, thrown.Problem);
        Assert.Single(Harness.Cloud.Servers);
    }

    /// <summary>A server with delete protection stays, and the terminate is refused, never reported as gone.</summary>
    [Fact]
    public async Task Terminate_ProtectedServer_IsRefused()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        server.DeleteProtected = true;

        var result = await Harness.Provider.TerminateServerAsync(
            Terminate(ProviderHarness.Reference(server)),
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

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.TerminateServerAsync(
                Terminate(ProviderHarness.Reference(server)),
                CancellationToken.None));
    }

    /// <summary>
    /// A terminate whose delete action fails throws, and the repeat answers AlreadyApplied once the server is gone.
    /// </summary>
    [Fact]
    public async Task Terminate_DeleteActionFails_ThrowsAndTheRepeatIsAlreadyApplied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var reference = ProviderHarness.Reference(server);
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
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
    }

    /// <summary>
    /// A plan change writes the resume marker before it powers the server off, and removes it only after the server is
    /// powered on again, so an interruption at any step leaves the marker behind. Nothing is written on the server.
    /// </summary>
    [Fact]
    public async Task ChangePlan_RunningServer_WritesTheMarkerFirstAndRemovesItLast()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var markedWhenPoweredOff = HetznerPlanChangeMark.None;
        Harness.Cloud.Override = request =>
        {
            if (request.Path.EndsWith("/poweroff", StringComparison.Ordinal))
            {
                // The in memory store completes synchronously, so reading its task result cannot block.
                markedWhenPoweredOff = Harness.State
                    .PlanChangeOfAsync(ProviderHarness.ServiceId, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }

            return null;
        };

        await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        var changes = Harness.Cloud.Requests.Where(request => request.Method != HttpMethod.Get).ToList();
        var steps = changes.Select(request => request.Method.Method + " " + request.Path.Split('/')[^1]).ToArray();
        Assert.Equal(["POST poweroff", "POST change_type", "POST poweron"], steps);
        Assert.Equal(HetznerPlanChangeMark.WasRunning, markedWhenPoweredOff);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(["hostpanel-service"], server.Labels.Keys.ToArray());
    }

    /// <summary>
    /// A plan change that stops after the power off and the marker is finished by its retry: the server is moved,
    /// powered on again and unmarked, because the marker says it was running.
    /// </summary>
    [Fact]
    public async Task ChangePlan_InterruptedBeforeTheMove_IsFinishedByTheRetryAndEndsRunning()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        FailOnce("change_type");

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None));

        Assert.Equal("off", server.Status);
        Assert.Equal("cx22", server.TypeName);
        Assert.Equal(HetznerPlanChangeMark.WasRunning, await MarkAsync());

        var retry = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal("running", server.Status);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>
    /// A plan change that moved the server and stopped before the power on is finished by its retry: the server is
    /// already on the new plan, so the retry only powers it on and removes the marker, and moves nothing twice.
    /// </summary>
    [Fact]
    public async Task ChangePlan_InterruptedAfterTheMove_IsFinishedByTheRetryWithThePowerOn()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        FailOnce("poweron");

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None));

        Assert.Equal("off", server.Status);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal(HetznerPlanChangeMark.WasRunning, await MarkAsync());

        var retry = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.Equal("running", server.Status);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/change_type"));
    }

    /// <summary>A server that was off before the plan change is moved and stays off: it is never powered on.</summary>
    [Fact]
    public async Task ChangePlan_ServerThatWasOff_StaysOff()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");

        var result = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal("off", server.Status);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>
    /// A plan change of a server that was off, interrupted before the move, is finished by its retry and the server
    /// still stays off: the marker records the state before the change, not the state at the retry.
    /// </summary>
    [Fact]
    public async Task ChangePlan_InterruptedOnAServerThatWasOff_StaysOffAfterTheRetry()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        FailOnce("change_type");

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None));

        Assert.Equal(HetznerPlanChangeMark.WasOff, await MarkAsync());

        var retry = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal("off", server.Status);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>
    /// A plan change of a running server that stops after the marker is written and before the power off leaves the
    /// server running with the marker, and its retry powers it off, moves it, powers it on and removes the marker.
    /// </summary>
    [Fact]
    public async Task ChangePlan_RunningServerInterruptedBeforeThePowerOff_IsFinishedByTheRetryAndEndsRunning()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        FailOnce("poweroff");

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None));

        Assert.Equal("running", server.Status);
        Assert.Equal("cx22", server.TypeName);
        Assert.Equal(HetznerPlanChangeMark.WasRunning, await MarkAsync());

        var retry = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal("running", server.Status);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(2, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>
    /// A server that was off has no power off to be interrupted: with the marker already written, the change moves it
    /// without one, never powers it on and removes the marker, even though a power off would have failed.
    /// </summary>
    [Fact]
    public async Task ChangePlan_OffServerWithTheMarkerAndNoPowerOff_IsMovedAndStaysOff()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        await Harness.State.SetPlanChangeAsync(
            ProviderHarness.ServiceId,
            HetznerPlanChangeMark.WasOff,
            CancellationToken.None);
        FailOnce("poweroff");

        var result = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("cx32", server.TypeName);
        Assert.Equal("off", server.Status);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweroff"));
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>
    /// A clean refusal of the move after the power off puts the server back as it was: a running server is powered on
    /// again, an off server stays off, the marker is removed, and the refusal is the answer.
    /// </summary>
    /// <param name="startStatus">The status of the server before the change.</param>
    /// <param name="powerOns">How many times the server is powered on.</param>
    [Theory]
    [InlineData("running", 1)]
    [InlineData("off", 0)]
    public async Task ChangePlan_MoveRefusedAfterThePowerOff_PutsTheServerBackAndRemovesTheMarker(
        string startStatus,
        int powerOns)
    {
        var server = Harness.Cloud.AddServer("web-0142", startStatus);
        Harness.Cloud.Override = request => request.Path.EndsWith("/change_type", StringComparison.Ordinal)
            ? FakeHetznerCloud.Error(HttpStatusCode.Forbidden, HetznerErrors.ProtectedCode)
            : null;

        var result = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal("cx22", server.TypeName);
        Assert.Equal(startStatus, server.Status);
        Assert.Equal(HetznerPlanChangeMark.None, await MarkAsync());
        Assert.Equal(powerOns, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/poweron"));
    }

    /// <summary>A server already on the plan, with no change under way, is a success and nothing is changed.</summary>
    [Fact]
    public async Task ChangePlan_AlreadyOnThePlan_IsAlreadyApplied()
    {
        var server = Harness.Cloud.AddServer("web-0142", typeName: "cx32");

        var result = await Harness.Provider.ChangePlanAsync(ChangeTo(server, "cx32"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.DoesNotContain(Harness.Cloud.Requests, request => request.Method != HttpMethod.Get);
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
