namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>The size limits the plugin puts on what it reads from the platform.</summary>
public static class HetznerLimits
{
    /// <summary>
    /// The most bytes of one answer the plugin reads: 4 MiB. A page of 50 servers is a few hundred kilobytes, so an
    /// answer beyond this is not the platform's, and it is thrown instead of being held in memory.
    /// </summary>
    public const int MaxResponseBytes = 4 * 1024 * 1024;

    /// <summary>
    /// The most seconds the headers of an answer, and then its body, may take: 30. An answer that is slower is
    /// thrown, because what it would have said is not known.
    /// </summary>
    public const int TimeoutSeconds = 30;

    /// <summary>Gets the deadline of the headers of an answer and of its body.</summary>
    public static TimeSpan Timeout { get; } = TimeSpan.FromSeconds(TimeoutSeconds);
}
