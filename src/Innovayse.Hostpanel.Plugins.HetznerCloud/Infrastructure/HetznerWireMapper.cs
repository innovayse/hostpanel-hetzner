using System.Globalization;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>
/// The one place the platform's JSON shapes become Domain types. A member the plugin cannot do without (a server's id,
/// name or server type) that is missing means the answer is not the platform's, and is thrown instead of guessed.
/// </summary>
internal static class HetznerWireMapper
{
    /// <summary>The problem reported for a server the plugin cannot identify.</summary>
    private const string MissingServer = "the answer holds a server without an id, a name or a server type";

    /// <summary>The number of members in a sample: the time and the value.</summary>
    private const int SampleLength = 2;

    /// <summary>The position of the value in a sample.</summary>
    private const int ValueIndex = 1;

    /// <summary>Maps a server.</summary>
    /// <param name="wire">
    /// The server as the platform described it, or <see langword="null"/> when the answer held none.
    /// </param>
    /// <returns>The server.</returns>
    /// <exception cref="HetznerApiException">The server, its id, its name or its server type is missing.</exception>
    public static HetznerServer ToServer(HetznerServerWire? wire)
    {
        var serverType = wire?.ServerType;
        if (wire is null || wire.Id <= 0 || string.IsNullOrEmpty(wire.Name))
        {
            throw new HetznerApiException(HetznerApiProblem.InvalidAnswer, MissingServer);
        }

        if (serverType is null || string.IsNullOrEmpty(serverType.Name))
        {
            throw new HetznerApiException(HetznerApiProblem.InvalidAnswer, MissingServer);
        }

        IReadOnlyDictionary<string, string> labels = wire.Labels ?? new Dictionary<string, string>();
        return new HetznerServer(
            wire.Id,
            wire.Name,
            HetznerServerStatuses.Parse(wire.Status),
            serverType.Name,
            labels,
            wire.PublicNet?.Ipv4?.Ip,
            HetznerAddresses.Ipv6From(wire.PublicNet?.Ipv6?.Ip),
            HetznerSizes.ToBytes(serverType.Memory),
            HetznerSizes.ToBytes(wire.PrimaryDiskSize ?? serverType.Disk),
            wire.OutgoingTraffic,
            wire.IncludedTraffic,
            !string.IsNullOrEmpty(wire.BackupWindow));
    }

    /// <summary>Maps a server type to a plan.</summary>
    /// <param name="wire">The server type.</param>
    /// <param name="location">
    /// The name of the location the plan must be offered in, or <see langword="null"/> for every location.
    /// </param>
    /// <returns>
    /// The plan, or <see langword="null"/> for a server type without a name, one the platform is withdrawing, or one
    /// that has no price in the location (a server type that names no prices is not trusted to be offered anywhere).
    /// </returns>
    public static VirtualServerPlan? ToPlan(HetznerServerTypeWire wire, string? location)
    {
        if (string.IsNullOrEmpty(wire.Name) || wire.IsDeprecated)
        {
            return null;
        }

        if (location is not null && wire.Prices?.Any(price => price.Location == location) is not true)
        {
            return null;
        }

        var memory = HetznerSizes.ToBytes(wire.Memory);
        var disk = HetznerSizes.ToBytes(wire.Disk);
        return new VirtualServerPlan(wire.Name, wire.Cores, memory, disk);
    }

    /// <summary>
    /// Maps a system image. Its name is its id: the name is what a create and a rebuild take, and it stays valid when
    /// the platform replaces the image by a newer build.
    /// </summary>
    /// <param name="wire">The image.</param>
    /// <returns>The image, or <see langword="null"/> for an image without a name or one that is deprecated.</returns>
    public static VirtualServerImage? ToImage(HetznerImageWire wire)
    {
        if (string.IsNullOrEmpty(wire.Name) || wire.Deprecated is not null)
        {
            return null;
        }

        var display = string.IsNullOrWhiteSpace(wire.Description) ? wire.Name : wire.Description;
        return new VirtualServerImage(wire.Name, display);
    }

    /// <summary>Maps a snapshot.</summary>
    /// <param name="wire">The image.</param>
    /// <returns>
    /// The snapshot, or <see langword="null"/> for an image without an id or a description: the plugin always gives a
    /// snapshot it makes a description, so such an image is not one of its own.
    /// </returns>
    public static HetznerSnapshot? ToSnapshot(HetznerImageWire wire)
    {
        if (wire.Id <= 0 || string.IsNullOrWhiteSpace(wire.Description))
        {
            return null;
        }

        var created = DateTimeOffset.TryParse(
            wire.Created,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var time);
        return new HetznerSnapshot(
            wire.Id,
            wire.Description,
            HetznerImageStatuses.Parse(wire.Status),
            created ? time : null,
            HetznerSizes.ToBytes(wire.ImageSize));
    }

    /// <summary>Maps the answer of a console request.</summary>
    /// <param name="wire">The answer.</param>
    /// <returns>The console.</returns>
    /// <exception cref="HetznerApiException">The answer holds no usable console address or password.</exception>
    public static HetznerConsole ToConsole(HetznerCommandReplyWire wire)
    {
        return HetznerConsole.From(wire.WebSocketAddress, wire.Password)
            ?? throw new HetznerApiException(
                HetznerApiProblem.InvalidAnswer,
                "the answer holds no usable console address");
    }

    /// <summary>
    /// Maps a metrics answer to the readings: the latest sample of the processor series. A sample that is not a time
    /// and a number written as text is not read, so a figure that cannot be read is absent instead of guessed.
    /// </summary>
    /// <param name="wire">The answer.</param>
    /// <returns>The readings; without a load when the answer holds no readable processor sample.</returns>
    public static HetznerReadings ToReadings(HetznerMetricsReplyWire wire)
    {
        var values = wire.Metrics?.TimeSeries?.GetValueOrDefault(HetznerSeries.Cpu)?.Values;
        var last = values is { Count: > 0 } ? SampleOf(values[^1]) : null;
        return HetznerReadings.FromCpu(last);
    }

    /// <summary>Maps a page of servers.</summary>
    /// <param name="wire">The answer.</param>
    /// <returns>The page.</returns>
    public static HetznerPage<HetznerServer> ToServerPage(HetznerServersWire wire)
    {
        var servers = (wire.Servers ?? []).Select(ToServer).ToList();
        var pagination = wire.Meta?.Pagination;
        return new HetznerPage<HetznerServer>(servers, pagination?.NextPage, pagination?.TotalEntries);
    }

    /// <summary>Maps a page of server types to plans, leaving out the ones that cannot be ordered.</summary>
    /// <param name="wire">The answer.</param>
    /// <param name="location">
    /// The name of the location the plans must be offered in, or <see langword="null"/> for every location.
    /// </param>
    /// <returns>The page.</returns>
    public static HetznerPage<VirtualServerPlan> ToPlanPage(HetznerServerTypesWire wire, string? location)
    {
        var plans = (wire.ServerTypes ?? [])
            .Select(type => ToPlan(type, location))
            .OfType<VirtualServerPlan>()
            .ToList();
        var pagination = wire.Meta?.Pagination;
        return new HetznerPage<VirtualServerPlan>(plans, pagination?.NextPage, pagination?.TotalEntries);
    }

    /// <summary>Maps a page of images, leaving out the ones that cannot be installed.</summary>
    /// <param name="wire">The answer.</param>
    /// <returns>The page.</returns>
    public static HetznerPage<VirtualServerImage> ToImagePage(HetznerImagesWire wire)
    {
        var images = (wire.Images ?? []).Select(ToImage).OfType<VirtualServerImage>().ToList();
        var pagination = wire.Meta?.Pagination;
        return new HetznerPage<VirtualServerImage>(images, pagination?.NextPage, pagination?.TotalEntries);
    }

    /// <summary>Maps a page of snapshots, leaving out the images that are not the plugin's own.</summary>
    /// <param name="wire">The answer.</param>
    /// <returns>The page.</returns>
    public static HetznerPage<HetznerSnapshot> ToSnapshotPage(HetznerImagesWire wire)
    {
        var snapshots = (wire.Images ?? []).Select(ToSnapshot).OfType<HetznerSnapshot>().ToList();
        var pagination = wire.Meta?.Pagination;
        return new HetznerPage<HetznerSnapshot>(snapshots, pagination?.NextPage, pagination?.TotalEntries);
    }

    /// <summary>Reads the value of one sample, a pair of a time and the value as text.</summary>
    /// <param name="sample">The pair.</param>
    /// <returns>The value, or <see langword="null"/> when the pair is not a time and a number as text.</returns>
    private static double? SampleOf(List<JsonElement> sample)
    {
        if (sample.Count != SampleLength || sample[ValueIndex].ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var parsed = double.TryParse(
            sample[ValueIndex].GetString(),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var value);
        return parsed ? value : null;
    }
}
