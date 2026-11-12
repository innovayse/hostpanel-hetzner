namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>The names and values of the query arguments the plugin sends.</summary>
public static class HetznerQuery
{
    /// <summary>The filter on a resource name.</summary>
    public const string Name = "name";

    /// <summary>The page number.</summary>
    public const string Page = "page";

    /// <summary>The page size.</summary>
    public const string PerPage = "per_page";

    /// <summary>The sort order.</summary>
    public const string Sort = "sort";

    /// <summary>
    /// The sort order that lists servers by id, oldest first, so a server created during a listing joins the end.
    /// </summary>
    public const string SortByIdAscending = "id:asc";

    /// <summary>The filter on the kind of image.</summary>
    public const string Type = "type";

    /// <summary>The kind of image the plugin installs: the operating system images the platform maintains.</summary>
    public const string TypeSystem = "system";

    /// <summary>The filter on the status of an image.</summary>
    public const string Status = "status";

    /// <summary>The status of an image that can be installed.</summary>
    public const string StatusAvailable = "available";
}
