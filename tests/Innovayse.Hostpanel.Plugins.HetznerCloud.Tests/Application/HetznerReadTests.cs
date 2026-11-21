using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>Usage, console, the plan and image lists, the server listing and the connection test.</summary>
public sealed class HetznerReadTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// The usage reports the power state, the plan's memory and disk, the traffic and the time of the reading.
    /// </summary>
    [Fact]
    public async Task Usage_RunningServer_ReportsWhatThePlatformKnows()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var result = await Harness.Provider.GetServerUsageAsync(ProviderHarness.On(server), CancellationToken.None);

        var usage = result.Value!;
        Assert.Equal(VirtualServerPowerState.Running, usage.State);
        Assert.Equal(30.26, usage.CpuPercent);
        Assert.Null(usage.MemoryUsedBytes);
        Assert.Equal(4L * 1_073_741_824, usage.MemoryLimitBytes);
        Assert.Null(usage.DiskUsedBytes);
        Assert.Equal(40L * 1_073_741_824, usage.DiskLimitBytes);
        Assert.Equal(1_000_000L, usage.BandwidthUsedBytes);
        Assert.Equal(21_990_232_555_520L, usage.BandwidthLimitBytes);
        Assert.Equal(ProviderHarness.Now, usage.ReadAt);
    }

    /// <summary>A suspended server reports the suspended state.</summary>
    [Fact]
    public async Task Usage_SuspendedServer_ReportsSuspended()
    {
        var server = Harness.Cloud.AddServer("web-0142", "off");
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        var result = await Harness.Provider.GetServerUsageAsync(ProviderHarness.On(server), CancellationToken.None);

        Assert.Equal(VirtualServerPowerState.Suspended, result.Value!.State);
    }

    /// <summary>The console answers the address with the password in its fragment.</summary>
    [Fact]
    public async Task Console_RunningServer_AnswersTheAddressWithThePasswordInTheFragment()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        var result = await Harness.Provider.CreateConsoleSessionAsync(
            ProviderHarness.On(server),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(
            $"{FakeHetznerCloud.ConsoleAddress}#password={FakeHetznerCloud.ConsolePassword}",
            result.Value!.Url);
        Assert.Equal(ProviderHarness.Now + HetznerConsole.Lifetime, result.Value.ExpiresAt);
    }

    /// <summary>
    /// The plan list holds every orderable plan once, with its size in bytes, and leaves out a deprecated one.
    /// </summary>
    [Fact]
    public async Task ListPlans_AnswersTheOrderablePlans()
    {
        var result = await Harness.Provider.ListPlansAsync(
            new VirtualServerCatalogContext(ProviderHarness.Server()),
            CancellationToken.None);

        var plans = result.Value!;
        Assert.Equal(["cx22", "cx32", "cx42"], plans.Select(plan => plan.Name).ToArray());
        Assert.Equal(new VirtualServerPlan("cx22", 2, 4L * 1_073_741_824, 40L * 1_073_741_824), plans[0]);
    }

    /// <summary>
    /// With a location saved, the plan list holds only the server types priced there, so a plan the location does not
    /// offer is never listed.
    /// </summary>
    [Fact]
    public async Task ListPlans_WithALocation_HoldsOnlyThePlansOfferedThere()
    {
        var fsn = new ProviderHarness(Location("fsn1"));
        var hel = new ProviderHarness(Location("hel1"));
        var catalogue = new VirtualServerCatalogContext(ProviderHarness.Server());

        var inFalkenstein = await fsn.Provider.ListPlansAsync(catalogue, CancellationToken.None);
        var inHelsinki = await hel.Provider.ListPlansAsync(catalogue, CancellationToken.None);

        Assert.Equal(["cx22", "cx32"], inFalkenstein.Value!.Select(plan => plan.Name).ToArray());
        Assert.Equal(["cx42"], inHelsinki.Value!.Select(plan => plan.Name).ToArray());
    }

    /// <summary>
    /// The usage of a running server asks for the processor metrics of the last five minutes, with the token in the
    /// header only, and reads the latest sample.
    /// </summary>
    [Fact]
    public async Task Usage_Metrics_AreAskedForTheCpuOfTheLastFiveMinutes()
    {
        var server = Harness.Cloud.AddServer("web-0142");

        await Harness.Provider.GetServerUsageAsync(ProviderHarness.On(server), CancellationToken.None);

        var request = Assert.Single(
            Harness.Cloud.Requests,
            candidate => candidate.Path.EndsWith("/metrics", StringComparison.Ordinal));
        Assert.Equal($"/v1/servers/{server.Id}/metrics", request.Path);
        Assert.Equal("cpu", request.Query["type"]);
        Assert.Equal("2026-11-11T09:30:00Z", request.Query["end"]);
        Assert.Equal("2026-11-11T09:25:00Z", request.Query["start"]);
        Assert.DoesNotContain(FakeHetznerCloud.Token, request.Path + request.RawQuery, StringComparison.Ordinal);
    }

    /// <summary>
    /// A load above one hundred is held at one hundred, one that is not a number is left out, and a series with no
    /// sample gives no load.
    /// </summary>
    /// <param name="sample">The latest sample the platform reports, as text, or <see langword="null"/>.</param>
    /// <param name="expected">The load the usage answers, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData("250.0", 100.0)]
    [InlineData("0", 0.0)]
    [InlineData("-3", null)]
    [InlineData("n/a", null)]
    [InlineData(null, null)]
    public async Task Usage_CpuSample_IsHeldBetweenZeroAndOneHundredOrLeftOut(string? sample, double? expected)
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.CpuSamples.Clear();
        if (sample is not null)
        {
            Harness.Cloud.CpuSamples.Add(sample);
        }

        var result = await Harness.Provider.GetServerUsageAsync(ProviderHarness.On(server), CancellationToken.None);

        Assert.Equal(expected, result.Value!.CpuPercent);
    }

    /// <summary>
    /// A metrics call the platform refuses in a way the plugin does not classify (it cannot process the input) leaves
    /// the load out, and the rest of the usage is still answered.
    /// </summary>
    [Fact]
    public async Task Usage_MetricsRefused_StillAnswersTheRest()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = request => request.Path.EndsWith("/metrics", StringComparison.Ordinal)
            ? FakeHetznerCloud.Error(HttpStatusCode.UnprocessableEntity, "invalid_input")
            : null;

        var result = await Harness.Provider.GetServerUsageAsync(ProviderHarness.On(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(result.Value!.CpuPercent);
        Assert.Equal(40L * 1_073_741_824, result.Value.DiskLimitBytes);
    }

    /// <summary>A rate limited metrics call leaves the outcome unknown, so it is thrown.</summary>
    [Fact]
    public async Task Usage_MetricsRateLimited_Throws()
    {
        var server = Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.Override = request => request.Path.EndsWith("/metrics", StringComparison.Ordinal)
            ? FakeHetznerCloud.Error(HttpStatusCode.TooManyRequests, "rate_limit_exceeded")
            : null;

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.GetServerUsageAsync(ProviderHarness.On(server), CancellationToken.None));
    }

    /// <summary>A server that is off, or suspended, has nothing to measure, so no metrics are asked for.</summary>
    [Fact]
    public async Task Usage_StoppedOrSuspendedServer_AsksForNoMetrics()
    {
        var stopped = Harness.Cloud.AddServer("web-0142", "off");
        var suspended = Harness.Cloud.AddServer("web-0143", serviceId: 43);
        await Harness.State.SetSuspendedAsync(43, true, CancellationToken.None);
        var context = new PanelAccountContext(
            ProviderHarness.Server(),
            new PanelService(43, ProviderHarness.Reference(suspended)));

        await Harness.Provider.GetServerUsageAsync(ProviderHarness.On(stopped), CancellationToken.None);
        var result = await Harness.Provider.GetServerUsageAsync(context, CancellationToken.None);

        Assert.Equal(VirtualServerPowerState.Suspended, result.Value!.State);
        Assert.DoesNotContain(
            Harness.Cloud.Requests,
            request => request.Path.EndsWith("/metrics", StringComparison.Ordinal));
    }

    /// <summary>A server that carries no service label was not created by this plugin and is never suspended.</summary>
    [Fact]
    public async Task ListServers_ServerWithoutAServiceLabel_IsActive()
    {
        Harness.Cloud.AddServer("stranger-0001", "off", serviceId: null);
        await Harness.State.SetSuspendedAsync(ProviderHarness.ServiceId, true, CancellationToken.None);

        var result = await Harness.Provider.ListServersAsync(
            new PanelListAccountsContext(ProviderHarness.Server(), null),
            CancellationToken.None);

        Assert.Equal(PanelAccountStatus.Active, Assert.Single(result.Accounts).Status);
    }

    /// <summary>Builds the settings that name a location.</summary>
    /// <param name="location">The location name.</param>
    /// <returns>The settings by key.</returns>
    private static Dictionary<string, string?> Location(string location)
    {
        return new Dictionary<string, string?> { [HetznerConfigKeys.Location] = location };
    }

    /// <summary>
    /// The image list holds every installable system image once, by name, and leaves out a deprecated one.
    /// </summary>
    [Fact]
    public async Task ListImages_AnswersTheInstallableImagesOnce()
    {
        var result = await Harness.Provider.ListImagesAsync(
            new VirtualServerCatalogContext(ProviderHarness.Server()),
            CancellationToken.None);

        var images = result.Value!;
        Assert.Equal(
            [new VirtualServerImage("ubuntu-24.04", "Ubuntu 24.04"), new VirtualServerImage("debian-12", "Debian 12")],
            images.ToArray());
        var request = Harness.Cloud.Requests.First();
        Assert.Equal("system", request.Query["type"]);
        Assert.Equal("available", request.Query["status"]);
    }

    /// <summary>
    /// The server listing pages through the project in id order and reports each server's plan and status.
    /// </summary>
    [Fact]
    public async Task ListServers_AnswersTheServersWithTheirStatus()
    {
        Harness.Cloud.AddServer("web-0142", typeName: "cx32");
        Harness.Cloud.AddServer("blog-0203", "off", serviceId: 43);
        await Harness.State.SetSuspendedAsync(43, true, CancellationToken.None);

        var result = await Harness.Provider.ListServersAsync(
            new PanelListAccountsContext(ProviderHarness.Server(), null),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(result.NextCursor);
        var names = result.Accounts.Select(account => account.Domain ?? string.Empty).ToArray();
        Assert.Equal(["web-0142", "blog-0203"], names);
        Assert.Equal(
            [PanelAccountStatus.Active, PanelAccountStatus.Suspended],
            result.Accounts.Select(account => account.Status).ToArray());
        Assert.Equal("cx32", result.Accounts[0].PackageName);
        Assert.Null(result.Accounts[0].ControlPanelUrl);
        Assert.Equal("id:asc", Harness.Cloud.Requests.Single().Query["sort"]);
    }

    /// <summary>A cursor this plugin did not issue is not followed.</summary>
    /// <param name="cursor">The cursor.</param>
    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task ListServers_ForeignCursor_Throws(string cursor)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => Harness.Provider.ListServersAsync(
                new PanelListAccountsContext(ProviderHarness.Server(), cursor),
                CancellationToken.None));
    }

    /// <summary>The connection test reports the number of servers and no version.</summary>
    [Fact]
    public async Task TestConnection_Reachable_ConnectsWithTheServerCount()
    {
        Harness.Cloud.AddServer("web-0142");
        Harness.Cloud.AddServer("blog-0203");

        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Null(result.Version);
        Assert.Equal(2, result.AccountCount);
    }

    /// <summary>
    /// A record that cannot be called is NotConfigured and nothing is sent: no token, a token with a space, or a server
    /// saved without SSL.
    /// </summary>
    /// <param name="token">The token, or <see langword="null"/>.</param>
    /// <param name="useSsl">The SSL setting.</param>
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("tok with space", true)]
    [InlineData(FakeHetznerCloud.Token, false)]
    public async Task TestConnection_UnusableRecord_IsNotConfiguredAndSendsNothing(string? token, bool useSsl)
    {
        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server(token, useSsl)),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.NotConfigured, result.Outcome);
        Assert.Empty(Harness.Cloud.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>
    /// A record that names a host or a port other than the API's is NotConfigured and nothing is sent, so the token
    /// cannot be steered to a stranger by a saved server record.
    /// </summary>
    /// <param name="host">The host name the record names.</param>
    /// <param name="port">The port the record names, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData("api.hetzner.example.test", null)]
    [InlineData("evil.example.test", null)]
    [InlineData(ProviderHarness.Host, 8443)]
    public async Task TestConnection_ForeignHostOrPort_IsNotConfiguredAndSendsNothing(string host, int? port)
    {
        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server(host: host, port: port)),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.NotConfigured, result.Outcome);
        Assert.Empty(Harness.Cloud.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>A token the platform refuses is AuthenticationFailed.</summary>
    [Fact]
    public async Task TestConnection_WrongToken_IsAuthenticationFailed()
    {
        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server("wrong-token")),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
    }

    /// <summary>A platform that cannot be reached is Unreachable, never an exception.</summary>
    [Fact]
    public async Task TestConnection_NotReachable_IsUnreachable()
    {
        var unreachable = new FakePanelTransport(new UnreachablePlatform());
        var provider = new HetznerCloudProvisioningProvider(
            ProviderHarness.Settings(null),
            Harness.Log,
            unreachable,
            Harness.Store,
            Harness.Clock);

        var result = await provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>A call the client's own timeout cuts off is Unreachable, never an exception.</summary>
    [Fact]
    public async Task TestConnection_ClientTimeout_IsUnreachable()
    {
        Harness.Cloud.Override = _ => throw new TaskCanceledException("The request timed out.");

        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>A server error, a rate limit and an answer that is not the platform's are all Unreachable.</summary>
    /// <param name="status">The HTTP status of the answer.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.OK)]
    public async Task TestConnection_UnusableAnswer_IsUnreachable(HttpStatusCode status)
    {
        var proxyPage = new StringContent("<html>proxy</html>");
        Harness.Cloud.Override = _ => new HttpResponseMessage(status) { Content = proxyPage };

        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }
}
