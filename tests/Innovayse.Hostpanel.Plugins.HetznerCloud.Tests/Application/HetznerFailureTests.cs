using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>
/// What happens when the outcome is unknown: the operations throw so the host retries, a cancellation passes through,
/// an invalid token is a refusal, and no secret is in what is thrown, returned or logged.
/// </summary>
public sealed class HetznerFailureTests
{
    /// <summary>
    /// A message that echoes caller text; a plugin that read it could be made to refuse or to accept by choosing a
    /// name.
    /// </summary>
    private const string EchoedMessage =
        "server name web-0142 is already used, image not found, resource_limit_exceeded";

    /// <summary>The answer of an operation that is refused for lack of access.</summary>
    private static readonly Answer Denied = new(PanelOperationOutcome.Refused, PanelRefusalReason.AccessDenied);

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Reads the outcome and the reason out of the answer of an operation that returns no value.</summary>
    /// <param name="pending">The call.</param>
    /// <returns>The outcome and the reason.</returns>
    private static async Task<Answer> AnswerOf(Task<PanelActionResult> pending)
    {
        var result = await pending;
        return new Answer(result.Outcome, result.Reason);
    }

    /// <summary>Reads the outcome and the reason out of the answer of an operation that returns a value.</summary>
    /// <typeparam name="T">The kind of value.</typeparam>
    /// <param name="pending">The call.</param>
    /// <returns>The outcome and the reason.</returns>
    private static async Task<Answer> AnswerOf<T>(Task<ValueResult<T, PanelRefusalReason>> pending)
        where T : class
    {
        var result = await pending;
        return new Answer(result.Outcome, result.Reason);
    }

    /// <summary>Reads the outcome and the reason out of the answer of the server listing.</summary>
    /// <param name="pending">The call.</param>
    /// <returns>The outcome and the reason.</returns>
    private static async Task<Answer> AnswerOf(Task<PanelAccountListResult> pending)
    {
        var result = await pending;
        return new Answer(result.Outcome, result.Reason);
    }

    /// <summary>Builds every operation that acts on an existing server, each as a call the test can run.</summary>
    /// <param name="context">The server record and the service every operation is given.</param>
    /// <param name="ct">The token every call is given.</param>
    /// <returns>The operations by name.</returns>
    private (string Name, Func<Task<Answer>> Call)[] Operations(PanelAccountContext context, CancellationToken ct)
    {
        var catalogue = new VirtualServerCatalogContext(context.Server);
        return
        [
            ("create", () => AnswerOf(Harness.Provider.CreateServerAsync(
                ProviderHarness.Create(name: "web-0999", server: context.Server), ct))),
            ("start", () => AnswerOf(Harness.Provider.StartServerAsync(context, ct))),
            ("stop", () => AnswerOf(Harness.Provider.StopServerAsync(context, ct))),
            ("reboot", () => AnswerOf(Harness.Provider.RebootServerAsync(context, ct))),
            ("suspend", () => AnswerOf(Harness.Provider.SuspendServerAsync(
                new PanelSuspendContext(context.Server, context.Service, "overdue"), ct))),
            ("unsuspend", () => AnswerOf(Harness.Provider.UnsuspendServerAsync(context, ct))),
            ("terminate", () => AnswerOf(Harness.Provider.TerminateServerAsync(
                new PanelTerminateContext(context.Server, context.Service, "cancelled"), ct))),
            ("rebuild", () => AnswerOf(Harness.Provider.RebuildServerAsync(
                new VirtualServerRebuildContext(context.Server, context.Service, "debian-12", "x"), ct))),
            ("change plan", () => AnswerOf(Harness.Provider.ChangePlanAsync(
                new PanelChangePackageContext(context.Server, context.Service, new PanelPackage("cx32")), ct))),
            ("reset password", () => AnswerOf(Harness.Provider.ResetRootPasswordAsync(
                new PanelChangePasswordContext(context.Server, context.Service, "x"), ct))),
            ("console", () => AnswerOf(Harness.Provider.CreateConsoleSessionAsync(context, ct))),
            ("usage", () => AnswerOf(Harness.Provider.GetServerUsageAsync(context, ct))),
            ("plans", () => AnswerOf(Harness.Provider.ListPlansAsync(catalogue, ct))),
            ("images", () => AnswerOf(Harness.Provider.ListImagesAsync(catalogue, ct))),
            ("list servers", () => AnswerOf(Harness.Provider.ListServersAsync(
                new PanelListAccountsContext(context.Server, null), ct))),
        ];
    }

    /// <summary>
    /// Transient and unknown answers leave the outcome unknown for every operation: each throws instead of answering,
    /// and what it throws names the HTTP status and the plain code and nothing the caller sent.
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
    [InlineData(HttpStatusCode.TooManyRequests, "resource_limit_exceeded")]
    public async Task EveryOperation_TransientOrUnknownAnswer_Throws(HttpStatusCode status, string code)
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = _ => FakeHetznerCloud.Error(status, code, EchoedMessage);

        foreach (var (name, call) in Operations(ProviderHarness.On(server), CancellationToken.None))
        {
            var thrown = await Assert.ThrowsAsync<HetznerApiException>(call);
            Assert.True(thrown.Message.StartsWith("Hetzner Cloud ", StringComparison.Ordinal), name);
            Assert.True(thrown.Message.Contains($"HTTP {(int)status}", StringComparison.Ordinal), name);
            Assert.True(thrown.Message.Contains(code, StringComparison.Ordinal), name);
            Assert.DoesNotContain("web-0142", thrown.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(FakeHetznerCloud.Token, thrown.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A message that echoes what the caller sent is never read: a limit or an unknown image named in the text of an
    /// unrelated error changes nothing.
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
    /// A token the platform rejects is a refusal with AccessDenied for every operation, and nothing is changed.
    /// </summary>
    [Fact]
    public async Task EveryOperation_RejectedToken_IsRefusedWithAccessDenied()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.AcceptedToken = "another-token";

        foreach (var (name, call) in Operations(ProviderHarness.On(server), CancellationToken.None))
        {
            var answer = await call();

            Assert.True(Denied == answer, $"{name} answered {answer}");
        }

        Assert.Single(Harness.Cloud.Servers);
        Assert.Equal("running", server.Status);
        Assert.Equal("cx22", server.TypeName);
        Assert.Equal(["hostpanel-service"], server.Labels.Keys.ToArray());
    }

    /// <summary>
    /// A record that names a host or a port other than the API's is refused with AccessDenied for every operation, and
    /// nothing is sent: the token never leaves for a stranger.
    /// </summary>
    /// <param name="host">The host name the record names.</param>
    /// <param name="port">The port the record names, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData("api.hetzner.example.test", null)]
    [InlineData("evil.example.test", null)]
    [InlineData(ProviderHarness.Host, 8443)]
    public async Task EveryOperation_ForeignHostOrPort_IsRefusedWithAccessDeniedAndSendsNothing(
        string host,
        int? port)
    {
        var server = Harness.Cloud.AddServer("web-0142");
        var foreign = new PanelAccountContext(
            ProviderHarness.Server(host: host, port: port),
            ProviderHarness.Service(ProviderHarness.Reference(server)));

        foreach (var (name, call) in Operations(foreign, CancellationToken.None))
        {
            var answer = await call();

            Assert.True(Denied == answer, $"{name} answered {answer}");
        }

        Assert.Empty(Harness.Cloud.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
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

        foreach (var (_, call) in Operations(ProviderHarness.On(server), cancelled.Token))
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

        var start = await Assert.ThrowsAsync<HetznerApiException>(
            () => provider.StartServerAsync(context, CancellationToken.None));
        var terminate = await Assert.ThrowsAsync<HetznerApiException>(
            () => provider.TerminateServerAsync(
                new PanelTerminateContext(context.Server, context.Service, "cancelled"),
                CancellationToken.None));
        var create = await Assert.ThrowsAsync<HetznerApiException>(
            () => provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));

        foreach (var thrown in new[] { start, terminate, create })
        {
            Assert.Equal(HetznerApiProblem.Unreachable, thrown.Problem);
            Assert.Null(thrown.InnerException);
            Assert.DoesNotContain("api.hetzner.cloud", thrown.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("api.hetzner.cloud", thrown.ToString(), StringComparison.Ordinal);
        }

        Assert.DoesNotContain(Harness.Log.Lines, line => line.Contains("api.hetzner.cloud", StringComparison.Ordinal));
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
    /// The results the host receives, and the contexts it sends, print without the root password, the console address
    /// or the token.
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

    /// <summary>What an operation answered: the outcome, and the reason when it refused.</summary>
    /// <param name="Outcome">How the operation ended.</param>
    /// <param name="Reason">Why it refused, or <see langword="null"/> when it did not.</param>
    private sealed record Answer(PanelOperationOutcome Outcome, PanelRefusalReason? Reason);
}
