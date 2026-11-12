using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;
using Microsoft.Extensions.Configuration;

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
        Assert.Null(usage.CpuPercent);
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
        server.Labels["hostpanel-suspended"] = "true";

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
        Assert.Null(result.Value.ExpiresAt);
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
        var suspended = Harness.Cloud.AddServer("blog-0203", "off");
        suspended.Labels["hostpanel-suspended"] = "true";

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
            new ConfigurationBuilder().Build(),
            Harness.Log,
            unreachable,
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
