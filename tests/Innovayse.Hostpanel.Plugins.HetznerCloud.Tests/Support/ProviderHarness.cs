using System.Globalization;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Store;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

/// <summary>
/// The provider wired the way the host wires it, with the real classes and only the outside faked: a fake Hetzner Cloud
/// behind a fake transport, a recording logger and a clock whose pauses take no time. It also builds the contexts the
/// tests send.
/// </summary>
internal sealed class ProviderHarness
{
    /// <summary>The moment the stopped clock shows.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 11, 9, 30, 0, TimeSpan.Zero);

    /// <summary>
    /// The root password every sample create asks for; synthetic. The platform cannot set it and the plugin never sends
    /// it.
    /// </summary>
    public const string SamplePassword = "Sample-pass-9154";

    /// <summary>
    /// The host name of the saved server: the one the plugin talks to. The fake handler answers it, so no request
    /// leaves the test process.
    /// </summary>
    public const string Host = "api.hetzner.cloud";

    /// <summary>The id of the service every sample context is for.</summary>
    public const int ServiceId = 42;

    /// <summary>Initializes the harness with an empty project.</summary>
    /// <param name="settings">The settings by key, such as <c>location</c>, or <see langword="null"/> for none.</param>
    public ProviderHarness(IReadOnlyDictionary<string, string?>? settings = null)
    {
        Cloud = new FakeHetznerCloud();
        Store = new InMemoryPluginStore();
        State = new HetznerServiceState(Store);
        Transport = new FakePanelTransport(Cloud);
        Log = new RecordingLogger<HetznerCloudProvisioningProvider>();
        Clock = new TestClock(Now);
        Provider = new HetznerCloudProvisioningProvider(Settings(settings), Log, Transport, Store, Clock);
    }

    /// <summary>Gets the fake Hetzner Cloud.</summary>
    public FakeHetznerCloud Cloud { get; }

    /// <summary>Gets the plugin store the provider keeps its state in.</summary>
    public InMemoryPluginStore Store { get; }

    /// <summary>Gets the state of the services as the provider reads it, over <see cref="Store"/>.</summary>
    public HetznerServiceState State { get; }

    /// <summary>Gets the fake transport.</summary>
    public FakePanelTransport Transport { get; }

    /// <summary>Gets the logger the provider writes to.</summary>
    public RecordingLogger<HetznerCloudProvisioningProvider> Log { get; }

    /// <summary>Gets the clock, which counts the pauses.</summary>
    public TestClock Clock { get; }

    /// <summary>Gets the provider under test.</summary>
    public HetznerCloudProvisioningProvider Provider { get; }

    /// <summary>
    /// Reads the resume marker of the plan change of the sample service without awaiting, for a fake of the platform
    /// that must answer synchronously while the provider is in the middle of a call. The in memory store completes
    /// every call synchronously, so the wait never blocks.
    /// </summary>
    /// <returns>What the marker says.</returns>
    public HetznerPlanChangeMark PlanChangeMarkNow()
    {
        return State.PlanChangeOfAsync(ServiceId, CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>Builds the configuration the host composes for the plugin.</summary>
    /// <param name="settings">The settings by key, or <see langword="null"/> for none.</param>
    /// <returns>The configuration.</returns>
    public static IConfiguration Settings(IReadOnlyDictionary<string, string?>? settings)
    {
        var values = (settings ?? new Dictionary<string, string?>())
            .ToDictionary(
                setting => $"integration:{HetznerCloudProvisioningProvider.PluginId}:{setting.Key}",
                setting => setting.Value);
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    /// <summary>Builds the saved server of the fake, reached over HTTPS on the default port.</summary>
    /// <param name="token">The token to use; the fake accepts <see cref="FakeHetznerCloud.Token"/>.</param>
    /// <param name="useSsl">The server's SSL setting.</param>
    /// <param name="host">The host name the record names; the plugin calls only <see cref="Host"/>.</param>
    /// <param name="port">The port the record names, or <see langword="null"/> for none.</param>
    /// <returns>The server.</returns>
    public static PanelServerConnection Server(
        string? token = FakeHetznerCloud.Token,
        bool useSsl = true,
        string host = Host,
        int? port = null)
    {
        return new PanelServerConnection(7, "cloud-one", host, null, port, useSsl, null, null, token);
    }

    /// <summary>Builds the provisioning reference the plugin issues for a server: its id as decimal text.</summary>
    /// <param name="server">The server.</param>
    /// <returns>The reference.</returns>
    public static string Reference(FakeServer server)
    {
        return server.Id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Builds the reference of a service.</summary>
    /// <param name="reference">The server's reference, or <see langword="null"/> for a create.</param>
    /// <returns>The service.</returns>
    public static PanelService Service(string? reference)
    {
        return new PanelService(ServiceId, reference);
    }

    /// <summary>Builds the context of an operation on one server.</summary>
    /// <param name="server">The server the context is for.</param>
    /// <returns>The context.</returns>
    public static PanelAccountContext On(FakeServer server)
    {
        return new PanelAccountContext(Server(), Service(Reference(server)));
    }

    /// <summary>Builds the context of an operation on a reference the platform does not hold.</summary>
    /// <returns>The context.</returns>
    public static PanelAccountContext OnUnknown()
    {
        return new PanelAccountContext(Server(), Service("999999"));
    }

    /// <summary>Builds a create for the sample client.</summary>
    /// <param name="name">The server name the host chose.</param>
    /// <param name="plan">The plan name.</param>
    /// <param name="image">The image id.</param>
    /// <param name="sshKey">An SSH public key, or <see langword="null"/> for none.</param>
    /// <param name="server">The server record the create carries, or <see langword="null"/> for the sample one.</param>
    /// <param name="options">The product options the create carries, or <see langword="null"/> for none.</param>
    /// <returns>The context.</returns>
    public static VirtualServerCreateContext Create(
        string name = "web-0142",
        string plan = "cx22",
        string image = "ubuntu-24.04",
        string? sshKey = null,
        PanelServerConnection? server = null,
        IReadOnlyDictionary<string, string>? options = null)
    {
        return new VirtualServerCreateContext(
            server ?? Server(),
            Service(null),
            new PanelClientRef("client-1", "owner@example.test", "Sample Client"),
            new PanelPackage(plan),
            image,
            name,
            SamplePassword,
            sshKey)
        {
            ProductOptions = options,
        };
    }
}
