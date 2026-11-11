namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>The limits of the paged lists of Hetzner Cloud.</summary>
public static class HetznerPaging
{
    /// <summary>The number of the first page.</summary>
    public const int FirstPage = 1;

    /// <summary>The items asked for on one page; Hetzner Cloud allows 50 at most.</summary>
    public const int PageSize = 50;

    /// <summary>
    /// The most pages a list is followed for; a list that goes on longer is not trusted and is thrown.
    /// </summary>
    public const int MaxPages = 200;
}
