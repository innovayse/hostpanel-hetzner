using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests;

/// <summary>
/// What the marketplace shows for the plugin: the tags in <c>plugin.json</c> and the cover image in the
/// <c>screenshots</c> folder that ships in the package. The marketplace refuses a package whose tags or images break
/// its rules, so these tests fail first, in this repository, instead of at publish time.
/// </summary>
public sealed partial class PluginListingTests
{
    /// <summary>The most tags a manifest may list.</summary>
    private const int MaxTags = 10;

    /// <summary>The largest screenshot the marketplace accepts, in bytes (2 MiB).</summary>
    private const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>The largest side of a screenshot the marketplace accepts, in pixels.</summary>
    private const int MaxSidePixels = 8000;

    /// <summary>The smallest side of the plugin icon, in pixels.</summary>
    private const int MinIconSidePixels = 32;

    /// <summary>The largest plugin icon the marketplace accepts, in bytes (256 KiB).</summary>
    private const int MaxIconBytes = 256 * 1024;

    /// <summary>The width every picture in the package is drawn at, in pixels.</summary>
    private const int ExpectedWidth = 1600;

    /// <summary>The height every picture in the package is drawn at, in pixels.</summary>
    private const int ExpectedHeight = 1000;

    /// <summary>The cover file name.</summary>
    private const string CoverFile = "hetzner-cloud-cover.webp";

    /// <summary>A tag: 2 to 30 lowercase letters, digits or hyphens.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[a-z0-9-]{2,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    /// <summary>The manifest lists one to ten tags, each well formed, none twice.</summary>
    [Fact]
    public void Manifest_ListsWellFormedTags()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        var tags = manifest.RootElement.TryGetProperty("tags", out var listed)
            ? listed.EnumerateArray().Select(tag => tag.GetString() ?? string.Empty).ToList()
            : [];

        Assert.NotEmpty(tags);
        Assert.True(tags.Count <= MaxTags, "A manifest lists at most 10 tags.");
        Assert.Equal(tags.Count, tags.Distinct().Count());
        Assert.All(tags, tag => Assert.Matches(TagPattern(), tag));
    }

    /// <summary>
    /// The cover is a real WebP image inside the marketplace limits, in the folder that ships in the package.
    /// </summary>
    [Fact]
    public void Cover_IsARealWebpImageWithinTheMarketplaceLimits()
    {
        var path = RepositoryFiles.Path("screenshots", CoverFile);
        var bytes = File.ReadAllBytes(path);
        var size = RepositoryFiles.WebpSize(bytes);

        Assert.InRange(bytes.Length, 1, MaxImageBytes);
        Assert.NotNull(size);
        Assert.InRange(size!.Value.Width, 1, MaxSidePixels);
        Assert.InRange(size.Value.Height, 1, MaxSidePixels);
        Assert.Equal(ExpectedWidth, size.Value.Width);
        Assert.Equal(ExpectedHeight, size.Value.Height);
    }

    /// <summary>
    /// Every image in the screenshots folder is a real WebP inside the marketplace limits, there are at most ten, and
    /// each has its editable SVG source in the design folder.
    /// </summary>
    [Fact]
    public void Screenshots_AreWithinTheMarketplaceLimitsAndHaveSources()
    {
        const int maxScreenshots = 10;
        var files = Directory.GetFiles(RepositoryFiles.Path("screenshots"), "*.webp");

        Assert.InRange(files.Length, 2, maxScreenshots);
        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            var size = RepositoryFiles.WebpSize(bytes);

            Assert.InRange(bytes.Length, 1, MaxImageBytes);
            Assert.NotNull(size);
            Assert.InRange(size!.Value.Width, 1, MaxSidePixels);
            Assert.InRange(size.Value.Height, 1, MaxSidePixels);
            Assert.Equal(ExpectedWidth, size.Value.Width);
            Assert.Equal(ExpectedHeight, size.Value.Height);
            var source = RepositoryFiles.Path("design", Path.GetFileNameWithoutExtension(file) + ".svg");
            Assert.True(File.Exists(source), file + " needs its SVG source");
        }
    }

    /// <summary>
    /// The editable source of the cover stays in the repository, so the picture can be changed without redrawing it.
    /// </summary>
    [Fact]
    public void Cover_HasItsSvgSource()
    {
        var path = RepositoryFiles.Path("design", "hetzner-cloud-cover.svg");

        Assert.True(File.Exists(path));
        Assert.Contains("<svg", File.ReadAllText(path), StringComparison.Ordinal);
    }

    /// <summary>
    /// The icon the manifest names is Hetzner's official app icon: a PNG file that is square, at least 32 pixels a side
    /// and small enough for the marketplace, so it stays readable at small sizes and on dark backgrounds.
    /// </summary>
    [Fact]
    public void Icon_IsTheOfficialSquareAppIconAsAPng()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        Assert.Equal("assets/icon.png", icon);
        var bytes = File.ReadAllBytes(RepositoryFiles.ProjectPath("assets", "icon.png"));
        var size = RepositoryFiles.PngSize(bytes);
        Assert.NotNull(size);
        Assert.Equal(size.Value.Width, size.Value.Height);
        Assert.InRange(size.Value.Width, MinIconSidePixels, MaxSidePixels);
        Assert.True(bytes.Length <= MaxIconBytes, "The icon must be at most 256 KiB.");
    }
}
