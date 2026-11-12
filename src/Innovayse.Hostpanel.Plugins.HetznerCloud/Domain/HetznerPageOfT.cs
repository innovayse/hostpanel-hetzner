namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>One page of a Hetzner Cloud list.</summary>
/// <typeparam name="T">The kind of item on the page.</typeparam>
/// <param name="Items">The items on this page; empty for an empty list.</param>
/// <param name="NextPage">The number of the next page, or <see langword="null"/> on the last page.</param>
/// <param name="TotalEntries">
/// How many items the whole list holds when the platform says, otherwise <see langword="null"/>.
/// </param>
public sealed record HetznerPage<T>(IReadOnlyList<T> Items, int? NextPage, int? TotalEntries);
