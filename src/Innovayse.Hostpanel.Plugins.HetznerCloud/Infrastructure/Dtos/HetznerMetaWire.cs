using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The meta block of a list answer.</summary>
/// <param name="Pagination">The paging block, or <see langword="null"/>.</param>
internal sealed record HetznerMetaWire([property: JsonPropertyName("pagination")] HetznerPaginationWire? Pagination);
