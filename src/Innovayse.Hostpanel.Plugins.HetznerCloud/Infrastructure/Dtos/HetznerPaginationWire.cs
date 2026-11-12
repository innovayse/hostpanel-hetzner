using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The paging block of a list answer.</summary>
/// <param name="NextPage">The number of the next page, or <see langword="null"/> on the last page.</param>
/// <param name="TotalEntries">How many items the whole list holds, or <see langword="null"/>.</param>
internal sealed record HetznerPaginationWire(
    [property: JsonPropertyName("next_page")] int? NextPage,
    [property: JsonPropertyName("total_entries")] int? TotalEntries);
