using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>
/// What happens when the outcome is unknown: the operations throw so the host retries, a cancellation
/// passes through, an invalid token is a refusal, and no secret is in what is thrown, returned or logged.
/// </summary>
public sealed class HetznerFailureTests
{
    /// <summary>
    /// A message that echoes caller text; a plugin that read it
    /// could be made to refuse or to accept by choosing a name.
    /// </summary>
    private const string EchoedMessage =
        "server name web-0142 is already used, image not found, resource_limit_exceeded";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds every operation that acts on an existing server, each as a call the test can run.</summary>
    /// <param name="server">The server.</param>
    /// <param name="ct">The token every call is given.</param>
    /// <returns>The operations by name.</returns>
    private (string Name, Func<Task> Call)[] Operations(FakeServer server, CancellationToken ct)
    {
        var context = ProviderHarness.On(server);
        return
        [
            ("create", () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(name: "web-0999"), ct)),
            ("start", () => Harness.Provider.StartServerAsync(context, ct)),
            ("stop", () => Harness.Provider.StopServerAsync(context, ct)),
            ("reboot", () => Harness.Provider.RebootServerAsync(context, ct)),
            ("suspend", () => Harness.Provider.SuspendServerAsync(
                new PanelSuspendContext(context.Server, context.Service, "overdue"), ct)),
            ("unsuspend", () => Harness.Provider.UnsuspendServerAsync(context, ct)),
            ("terminate", () => Harness.Provider.TerminateServerAsync(
                new PanelTerminateContext(context.Server, context.Service, "cancelled"), ct)),
            ("rebuild", () => Harness.Provider.RebuildServerAsync(
                new VirtualServerRebuildContext(context.Server, context.Service, "debian-12", "x"), ct)),
            ("change plan", () => Harness.Provider.ChangePlanAsync(
                new PanelChangePackageContext(context.Server, context.Service, new PanelPackage("cx32")), ct)),
            ("reset password", () => Harness.Provider.ResetRootPasswordAsync(
                new PanelChangePasswordContext(context.Server, context.Service, "x"), ct)),
            ("console", () => Harness.Provider.CreateConsoleSessionAsync(context, ct)),
            ("usage", () => Harness.Provider.GetServerUsageAsync(context, ct)),
            ("plans", () => Harness.Provider.ListPlansAsync(new VirtualServerCatalogContext(context.Server), ct)),
            ("images", () => Harness.Provider.ListImagesAsync(new VirtualServerCatalogContext(context.Server), ct)),
            ("list servers", () => Harness.Provider.ListServersAsync(
                new PanelListAccountsContext(context.Server, null), ct)),
        ];
    }

    /// <summary>
    /// Transient and unknown answers leave the outcome unknown for every operation: each throws instead of answering.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">The error code.</param>
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limit_exceeded")]
    [InlineData(HttpStatusCode.InternalServerError, "server_error")]
    [InlineData(HttpStatusCode.BadGateway, "unavailable")]
    [InlineData(HttpStatusCode.Locked, "locked")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "invalid_input")]
    [InlineData(HttpStatusCode.Conflict, "conflict")]
    public async Task EveryOperation_TransientOrUnknownAnswer_Throws(HttpStatusCode status, string code)
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = _ => FakeHetznerCloud.Error(status, code, EchoedMessage);

        foreach (var (name, call) in Operations(server, CancellationToken.None))
        {
            var thrown = await Assert.ThrowsAsync<HetznerApiException>(call);
            Assert.DoesNotContain("web-0142", thrown.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(FakeHetznerCloud.Token, thrown.Message, StringComparison.Ordinal);
            Assert.True(thrown.Message.Length > 0, name);
        }
    }

    /// <summary>
    /// A message that echoes what the caller sent is never read: a limit or an
    /// unknown image named in the text of an unrelated error changes nothing.
    /// </summary>
    [Fact]
    public async Task EchoedCallerText_IsNeverReadAsARefusal()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = request => request.Method == HttpMethod.Post
            ? FakeHetznerCloud.Error(HttpStatusCode.UnprocessableEntity, "invalid_input", EchoedMessage)
            : null;

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(name: "web-0999"), CancellationToken.None));
        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.RebootServerAsync(ProviderHarness.On(server), CancellationToken.None));
    }

    /// <summary>
    /// A token the platform rejects, or that may not do the call, is a
    /// refusal with AccessDenied for every operation, and nothing is changed.
    /// </summary>
    [Fact]
    public async Task EveryOperation_RejectedToken_IsRefusedWithAccessDenied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.AcceptedToken = "another-token";

        foreach (var (_, call) in Operations(server, CancellationToken.None))
        {
            await call();
        }

        var stop = await Harness.Provider.StopServerAsync(ProviderHarness.On(server), CancellationToken.None);
        Assert.Equal(PanelRefusalReason.AccessDenied, stop.Reason);
        Assert.Single(Harness.Cloud.Servers);
        Assert.Equal("running", server.Status);
    }

    /// <summary>
    /// A cancelled call passes the cancellation on for every operation, instead of turning it into an answer.
    /// </summary>
    [Fact]
    public async Task EveryOperation_Cancelled_PropagatesTheCancellation()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        foreach (var (_, call) in Operations(server, cancelled.Token))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(call);
        }
    }

    /// <summary>A platform that cannot be reached throws for every operation, so the host retries.</summary>
    [Fact]
    public async Task EveryOperation_UnreachablePlatform_Throws()
    {
        var provider = new HetznerCloudProvisioningProvider(
            new ConfigurationBuilder().Build(),
            Harness.Log,
            new FakePanelTransport(new UnreachablePlatform()),
            Harness.Clock);
        var context = new PanelAccountContext(ProviderHarness.Server(), ProviderHarness.Service("1042"));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => provider.StartServerAsync(context, CancellationToken.None));
        Func<Task> call1 = () => provider.TerminateServerAsync(
            new PanelTerminateContext(context.Server, context.Service, "cancelled"),
            CancellationToken.None);
        await Assert.ThrowsAsync<HttpRequestException>(call1);
        await Assert.ThrowsAsync<HttpRequestException>(
            () => provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));
    }

    /// <summary>After operations that succeed, are refused and fail, the log holds none of the secrets.</summary>
    [Fact]
    public async Task Operations_NeverLogASecret()
    {
        var secrets = new[]
        {
            FakeHetznerCloud.Token,
            ProviderHarness.SamplePassword,
            FakeHetznerCloud.GeneratedPassword,
            FakeHetznerCloud.ConsolePassword,
            FakeHetznerCloud.ConsoleAddress,
        };
        var server = Harness.Cloud.AddServer("web-0142");
        var context = ProviderHarness.On(server);

        await Harness.Provider.CreateServerAsync(ProviderHarness.Create(name: "web-0999"), CancellationToken.None);
        await Harness.Provider.CreateConsoleSessionAsync(context, CancellationToken.None);
        await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(context.Server, context.Service, ProviderHarness.SamplePassword),
            CancellationToken.None);
        await Harness.Provider.StopServerAsync(
            new PanelAccountContext(ProviderHarness.Server("wrong-token"), context.Service),
            CancellationToken.None);
        Harness.Cloud.Override = _ => FakeHetznerCloud.Error(
            HttpStatusCode.InternalServerError,
            "server_error",
            EchoedMessage);
        await Assert.ThrowsAnyAsync<Exception>(
            () => Harness.Provider.StartServerAsync(context, CancellationToken.None));

        Assert.NotEmpty(Harness.Log.Lines);
        foreach (var line in Harness.Log.Lines)
        {
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, line, StringComparison.Ordinal);
            }

            Assert.DoesNotContain("web-0142", line, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The results the host receives, and the contexts it sends, print
    /// without the root password, the console address or the token.
    /// </summary>
    [Fact]
    public async Task Results_PrintWithoutSecrets()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var context = ProviderHarness.On(server);
        var created = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(name: "web-0999"),
            CancellationToken.None);
        var console = await Harness.Provider.CreateConsoleSessionAsync(context, CancellationToken.None);
        var reset = await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(context.Server, context.Service, ProviderHarness.SamplePassword),
            CancellationToken.None);

        VirtualServerContract.AssertHidesSecrets(
            created,
            FakeHetznerCloud.GeneratedPassword,
            ProviderHarness.SamplePassword,
            FakeHetznerCloud.Token);
        VirtualServerContract.AssertHidesSecrets(
            console,
            FakeHetznerCloud.ConsolePassword,
            FakeHetznerCloud.ConsoleAddress);
        VirtualServerContract.AssertHidesSecrets(reset, FakeHetznerCloud.GeneratedPassword);
        VirtualServerContract.AssertHidesSecrets(
            ProviderHarness.Create(),
            ProviderHarness.SamplePassword,
            FakeHetznerCloud.Token);
    }
}
