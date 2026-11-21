using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Store;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>
    /// Reads the manifest the way the SDK types describe it: camelCase names, enum names in any case.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest copied next to the test assembly.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        return JsonSerializer.Deserialize<PluginManifest>(text, Options)!;
    }

    /// <summary>
    /// The manifest declares version 2, a provisioning plugin owned by Innovayse, and the id the provider names.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresAV2ProvisioningPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Provisioning, manifest.Type);
        Assert.Equal(HetznerCloudProvisioningProvider.PluginId, manifest.Id);
        Assert.Equal("hetzner-cloud", manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("Innovayse", manifest.Author);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest promises the virtual server, listing, snapshot and console capabilities, and lists a well formed
    /// server module, as the host requires. The backups of a product are an option of the create, not an interface, so
    /// the backup capability is not declared.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheVirtualServerCapabilitiesAndAServerModule()
    {
        var manifest = Load();

        Assert.Equal(
            new[]
            {
                PluginCapabilities.VirtualServer,
                PluginCapabilities.VirtualServerList,
                PluginCapabilities.VirtualServerSnapshots,
                PluginCapabilities.VirtualServerConsole,
            },
            manifest.Capabilities.ToArray());
        Assert.Equal(new[] { "hetzner-cloud" }, manifest.ServerModules.ToArray());
        Assert.Empty(PluginServerModules.Validate(manifest.ServerModules));
    }

    /// <summary>
    /// The entry point names the provider class, which implements exactly the interfaces the capabilities promise and
    /// no panel contract.
    /// </summary>
    [Fact]
    public void Manifest_EntryPointIsTheVirtualServerProvider()
    {
        var type = typeof(HetznerCloudProvisioningProvider).Assembly.GetType(Load().EntryPoint);

        Assert.Equal(typeof(HetznerCloudProvisioningProvider), type);
        Assert.True(typeof(IVirtualServerPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IVirtualServerListPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IVirtualServerSnapshotPlugin).IsAssignableFrom(type));
        Assert.False(typeof(IVirtualServerBackupPlugin).IsAssignableFrom(type));
        Assert.False(typeof(IVirtualServerFirewallPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IProvisioningPlugin).IsAssignableFrom(type));
        Assert.False(typeof(IProvisioningPanelPlugin).IsAssignableFrom(type));
    }

    /// <summary>
    /// The provider has the one public constructor the host activates, and it takes the configuration, the transport
    /// and the plugin store its state lives in.
    /// </summary>
    [Fact]
    public void Provider_HasOnePublicConstructorThatTakesTheConfigurationTheTransportAndTheStore()
    {
        var constructor = Assert.Single(typeof(HetznerCloudProvisioningProvider).GetConstructors());

        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType.Name == "IConfiguration");
        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(IPanelTransport));
        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(IPluginStore));
    }

    /// <summary>
    /// The manifest declares exactly the settings the code reads, under the keys of <c>HetznerConfigKeys</c>, and none
    /// of them is required: a plugin saved without them lets the platform choose.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheOptionalSettingsTheCodeReads()
    {
        var settings = Load().GetSettings();

        Assert.Equal(
            [HetznerConfigKeys.Location, HetznerConfigKeys.FirewallId, HetznerConfigKeys.NetworkId],
            settings.Select(setting => setting.Key).ToArray());
        Assert.Equal(
            [PluginSettingType.Text, PluginSettingType.Number, PluginSettingType.Number],
            settings.Select(setting => setting.Type).ToArray());
        Assert.All(settings, setting => Assert.False(setting.Required));
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(HetznerCloudProvisioningProvider).Assembly.GetName().Version!;

        Assert.Equal(
            Version.Parse(Load().Version),
            new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build));
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var assembly = typeof(HetznerCloudProvisioningProvider).Assembly;
        var sdk = assembly.GetReferencedAssemblies().Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version!.Major);
    }
}
