using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>
/// Creating a server: what is sent, what is answered, how a repeat is recognised and what is refused.
/// </summary>
public sealed class HetznerCreateTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// A create sends the name, the plan, the image and the service label, waits for the actions and answers the
    /// generated password.
    /// </summary>
    [Fact]
    public async Task Create_NewServer_IsCreatedAndAnswersTheReferenceAddressesAndPassword()
    {
        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var server = Harness.Cloud.Find("web-0142")!;
        Assert.Equal(
            ProviderHarness.Reference(server),
            result.Value!.ProvisioningRef);
        Assert.StartsWith("192.0.2.", result.Value.IpAddress, StringComparison.Ordinal);
        Assert.Equal($"2001:db8:{server.Id}::1", result.Value.Ipv6Address);
        Assert.Equal(FakeHetznerCloud.GeneratedPassword, result.Value.GeneratedPassword);
        Assert.Equal("cx22", server.TypeName);
        Assert.Equal("ubuntu-24.04", server.Image);
        Assert.Equal("42", server.Labels["hostpanel-service"]);
        Assert.Equal(2, Harness.Clock.Pauses);
        Assert.DoesNotContain(
            ProviderHarness.SamplePassword,
            Harness.Cloud.Requests.Single(request => request.Method == HttpMethod.Post).Body,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A server that holds the name with the label of the same service is the earlier attempt: no second server, no
    /// password.
    /// </summary>
    [Fact]
    public async Task Create_EarlierAttemptOfTheSameService_IsAlreadyApplied()
    {
        var earlier = Harness.Cloud.AddServer("web-0142", serviceId: 42);

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(
            ProviderHarness.Reference(earlier),
            result.Value!.ProvisioningRef);
        Assert.Null(result.Value.GeneratedPassword);
        Assert.True(result.Value.PasswordUnknown);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, "servers"));
    }

    /// <summary>
    /// An earlier attempt that is still being created is not answered yet: the create throws so the host retries when
    /// the server has settled, and nothing is created.
    /// </summary>
    [Fact]
    public async Task Create_EarlierAttemptStillBeingCreated_Throws()
    {
        Harness.Cloud.AddServer("web-0142", "initializing", serviceId: 42);

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, "servers"));
    }

    /// <summary>
    /// A server of another service, or with no label, that holds the name is a stranger's: the name is refused and
    /// nothing is changed.
    /// </summary>
    /// <param name="serviceId">The service label of the stranger's server, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(43)]
    public async Task Create_NameHeldByAStranger_IsRefusedWithNameInvalid(int? serviceId)
    {
        Harness.Cloud.AddServer("web-0142", serviceId: serviceId);

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, "servers"));
    }

    /// <summary>
    /// A create that loses a race to the same service's own attempt answers the winner instead of a refusal.
    /// </summary>
    [Fact]
    public async Task Create_NameTakenByARacingAttempt_AnswersTheWinner()
    {
        var created = false;
        Harness.Cloud.Override = request =>
        {
            if (request.Method == HttpMethod.Post && request.Path == "/v1/servers" && !created)
            {
                created = true;
                Harness.Cloud.AddServer("web-0142", serviceId: 42);
                return FakeHetznerCloud.Error(HttpStatusCode.Conflict, "uniqueness_error", "name web-0142 is taken");
            }

            return null;
        };

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Single(Harness.Cloud.Servers);
    }

    /// <summary>A name that is not a valid host name is refused before any request is sent.</summary>
    [Fact]
    public async Task Create_InvalidName_IsRefusedWithoutARequest()
    {
        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(name: "Web_0142"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
        Assert.Empty(Harness.Cloud.Requests);
    }

    /// <summary>A plan the platform does not offer, and a deprecated one, are refused with PackageUnknown.</summary>
    /// <param name="plan">The plan name.</param>
    [Theory]
    [InlineData("cx99")]
    [InlineData("cx11")]
    public async Task Create_UnknownPlan_IsRefusedWithPackageUnknown(string plan)
    {
        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(plan: plan),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, "servers"));
    }

    /// <summary>An image the platform does not offer, and a deprecated one, are refused with ImageUnknown.</summary>
    /// <param name="image">The image id.</param>
    [Theory]
    [InlineData("nope-1")]
    [InlineData("ubuntu-18.04")]
    public async Task Create_UnknownImage_IsRefusedWithImageUnknown(string image)
    {
        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(image: image),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.ImageUnknown, result.Reason);
        Assert.Equal(0, Harness.Cloud.Count(HttpMethod.Post, "servers"));
    }

    /// <summary>A resource limit of the project is a refusal with LimitReached.</summary>
    [Fact]
    public async Task Create_ProjectAtItsLimit_IsRefusedWithLimitReached()
    {
        Harness.Cloud.Override = request => request.Method == HttpMethod.Post && request.Path == "/v1/servers"
            ? FakeHetznerCloud.Error(HttpStatusCode.Forbidden, "resource_limit_exceeded")
            : null;

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.LimitReached, result.Reason);
    }

    /// <summary>
    /// An SSH key is authorized for the root user through the first boot configuration, written as one quoted line.
    /// </summary>
    [Fact]
    public async Task Create_WithSshKey_SendsItAsUserData()
    {
        await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(sshKey: "ssh-ed25519 AAAAC3Example user@example.test"),
            CancellationToken.None);

        var userData = Harness.Cloud.Find("web-0142")!.UserData;
        Assert.NotNull(userData);
        Assert.Contains("\"ssh-ed25519 AAAAC3Example user@example.test\"", userData, StringComparison.Ordinal);
    }

    /// <summary>A create without a key sends no user data at all.</summary>
    [Fact]
    public async Task Create_WithoutSshKey_SendsNoUserData()
    {
        await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        using var body = JsonDocument.Parse(
            Harness.Cloud.Requests.Single(request => request.Method == HttpMethod.Post).Body);
        Assert.False(body.RootElement.TryGetProperty("user_data", out _));
    }

    /// <summary>A key that is not one line of an OpenSSH key is refused before any request is sent.</summary>
    [Fact]
    public async Task Create_MalformedSshKey_IsRefusedWithoutARequest()
    {
        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(sshKey: "ssh-ed25519 AAAA\nruncmd: [x]"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Cloud.Requests);
    }

    /// <summary>
    /// A create whose action ends in an error throws, so the host retries; the retry finds the server by its label.
    /// </summary>
    [Fact]
    public async Task Create_ActionFails_ThrowsAndTheRetryFindsTheServer()
    {
        Harness.Cloud.ActionError = "action_failed";
        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));

        Harness.Cloud.ActionError = null;
        var retry = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, retry.Outcome);
        Assert.Single(Harness.Cloud.Servers);
    }

    /// <summary>An action that is still running after the last read throws instead of waiting for ever.</summary>
    [Fact]
    public async Task Create_ActionNeverFinishes_ThrowsAfterTheBoundedWait()
    {
        Harness.Cloud.ActionPolls = int.MaxValue;

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.Equal(
            Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration.HetznerPolling.MaxAttempts,
            Harness.Clock.Pauses);
    }

    /// <summary>
    /// With nothing saved, the create names no location, no firewall and no network, so the platform chooses and the
    /// body is as it always was.
    /// </summary>
    [Fact]
    public async Task Create_NoSettings_LeavesLocationFirewallAndNetworkOutOfTheBody()
    {
        await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        var order = Harness.Cloud.Requests.Single(request => request.Method == HttpMethod.Post);
        using var body = JsonDocument.Parse(order.Body);
        Assert.False(body.RootElement.TryGetProperty("location", out _));
        Assert.False(body.RootElement.TryGetProperty("firewalls", out _));
        Assert.False(body.RootElement.TryGetProperty("networks", out _));
    }

    /// <summary>The saved location, firewall and private network reach the platform on a create.</summary>
    [Fact]
    public async Task Create_SavedSettings_AreSent()
    {
        var harness = new ProviderHarness(
            new Dictionary<string, string?>
            {
                [HetznerConfigKeys.Location] = "nbg1",
                [HetznerConfigKeys.FirewallId] = "4711",
                [HetznerConfigKeys.NetworkId] = "9001",
            });

        await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        var server = harness.Cloud.Find("web-0142")!;
        Assert.Equal("nbg1", server.Location);
        Assert.Equal([4711L], server.FirewallIds);
        Assert.Equal([9001L], server.NetworkIds);
    }

    /// <summary>
    /// A setting that cannot be understood refuses the create and sends nothing, so a half understood configuration
    /// never creates a server that bills.
    /// </summary>
    /// <param name="key">The key of the setting.</param>
    /// <param name="value">The value that cannot be read.</param>
    [Theory]
    [InlineData("location", "Falkenstein 1")]
    [InlineData("location", "fsn1&x=1")]
    [InlineData("firewallId", "abc")]
    [InlineData("firewallId", "0")]
    [InlineData("firewallId", "-4")]
    [InlineData("networkId", "1.5")]
    public async Task Create_UnusableSetting_IsRefusedWithoutARequest(string key, string value)
    {
        var harness = new ProviderHarness(new Dictionary<string, string?> { [key] = value });

        var result = await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(harness.Cloud.Requests);
    }

    /// <summary>A plan the saved location does not offer is refused as an unknown plan, and nothing is made.</summary>
    [Fact]
    public async Task Create_PlanNotOfferedInTheLocation_IsRefusedAsUnknown()
    {
        var harness = new ProviderHarness(new Dictionary<string, string?> { [HetznerConfigKeys.Location] = "fsn1" });

        var result = await harness.Provider.CreateServerAsync(
            ProviderHarness.Create(plan: "cx42"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Empty(harness.Cloud.Servers);
    }

    /// <summary>The product options win over the plugin wide settings on a create.</summary>
    [Fact]
    public async Task Create_ProductOptions_WinOverTheSettings()
    {
        var harness = new ProviderHarness(new Dictionary<string, string?> { [HetznerConfigKeys.Location] = "fsn1" });
        var options = new Dictionary<string, string>
        {
            [HetznerOptionKeys.Location] = "nbg1",
            [HetznerOptionKeys.NetworkId] = "9002",
        };

        await harness.Provider.CreateServerAsync(ProviderHarness.Create(options: options), CancellationToken.None);

        var server = harness.Cloud.Find("web-0142")!;
        Assert.Equal("nbg1", server.Location);
        Assert.Equal([9002L], server.NetworkIds);
        Assert.False(server.BackupsEnabled);
    }

    /// <summary>A product option that cannot be understood refuses the create and sends nothing.</summary>
    [Fact]
    public async Task Create_UnusableProductOption_IsRefusedWithoutARequest()
    {
        var options = new Dictionary<string, string> { [HetznerOptionKeys.Backups] = "maybe" };

        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(options: options),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Cloud.Requests);
    }

    /// <summary>A product that asks for backups gets them switched on once the server exists.</summary>
    [Fact]
    public async Task Create_WithBackups_SwitchesTheBackupOnOnce()
    {
        var options = new Dictionary<string, string> { [HetznerOptionKeys.Backups] = "true" };

        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(options: options),
            CancellationToken.None);

        var server = Harness.Cloud.Find("web-0142")!;
        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.True(server.BackupsEnabled);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{server.Id}/actions/enable_backup"));
    }

    /// <summary>A product without backups never touches the backup of the server.</summary>
    [Fact]
    public async Task Create_WithoutBackups_NeverSwitchesTheBackupOn()
    {
        var options = new Dictionary<string, string> { [HetznerOptionKeys.Backups] = "false" };

        await Harness.Provider.CreateServerAsync(ProviderHarness.Create(options: options), CancellationToken.None);

        Assert.DoesNotContain(
            Harness.Cloud.Requests,
            request => request.Path.EndsWith("/enable_backup", StringComparison.Ordinal));
    }

    /// <summary>
    /// A repeated create finds a server whose backup was never switched on and switches it on, and a repeat after that
    /// does not call the platform again.
    /// </summary>
    [Fact]
    public async Task Create_RepeatedWithBackups_SwitchesTheBackupOnOnlyWhenItIsOff()
    {
        var earlier = Harness.Cloud.AddServer("web-0142", serviceId: 42);
        var options = new Dictionary<string, string> { [HetznerOptionKeys.Backups] = "true" };

        var first = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(options: options),
            CancellationToken.None);
        var second = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(options: options),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, second.Outcome);
        Assert.True(earlier.BackupsEnabled);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, $"servers/{earlier.Id}/actions/enable_backup"));
    }

    /// <summary>
    /// A refused backup is never a final answer, which would leave a billed server with no service: the create throws
    /// so the host repeats it, and the repeat finds the server and switches the backup on.
    /// </summary>
    [Fact]
    public async Task Create_BackupRefused_ThrowsAndTheRepeatSwitchesTheBackupOn()
    {
        Harness.Cloud.Override = request => request.Path.EndsWith("/enable_backup", StringComparison.Ordinal)
            ? FakeHetznerCloud.Error(HttpStatusCode.Forbidden, "forbidden")
            : null;
        var options = new Dictionary<string, string> { [HetznerOptionKeys.Backups] = "true" };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(options: options), CancellationToken.None));

        Assert.Equal(HetznerApiProblem.ActionFailed, thrown.Problem);
        Harness.Cloud.Override = null;
        var repeat = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(options: options),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Equal(1, Harness.Cloud.Count(HttpMethod.Post, "servers"));
    }
}
