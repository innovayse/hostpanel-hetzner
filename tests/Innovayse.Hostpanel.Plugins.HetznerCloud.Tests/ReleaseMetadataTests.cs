using System.Text.Json;
using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests;

/// <summary>
/// What a release must carry so the marketplace can show it completely: the optional manifest members that state the
/// host range, the permissions, the licence and the documentation and support links, and a <c>CHANGELOG.md</c> section
/// for the version, because the changelog ships inside the signed package and the marketplace takes the release notes
/// of the uploaded version from it. The marketplace refuses a version without notes, so these tests fail first, in this
/// repository, instead of at publish time.
/// </summary>
public sealed class ReleaseMetadataTests
{
    /// <summary>The shortest release notes the marketplace accepts, in characters.</summary>
    private const int MinNotesLength = 10;

    /// <summary>The longest release notes the marketplace accepts, in characters.</summary>
    private const int MaxNotesLength = 10000;

    /// <summary>The permission names a manifest may declare.</summary>
    private static readonly string[] KnownPermissions =
    [
        "process",
        "rawSockets",
        "reflectionEmit",
        "nativeInterop",
        "fileSystem",
    ];

    /// <summary>A strict <c>major.minor.patch</c> version, the only form the host range accepts.</summary>
    private static readonly Regex StrictVersion = new(@"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant);

    /// <summary>Reads the lines of the changelog as written in the repository.</summary>
    /// <returns>The lines of <c>CHANGELOG.md</c>.</returns>
    private static string[] ReadChangelogLines()
    {
        return File.ReadAllLines(RepositoryFiles.Path("CHANGELOG.md"));
    }

    /// <summary>Reads a text member of the manifest.</summary>
    /// <param name="manifest">The parsed manifest.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The text, or <see langword="null"/> when the member is missing or is not text.</returns>
    private static string? Text(JsonDocument manifest, string name)
    {
        return manifest.RootElement.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String
            ? member.GetString()
            : null;
    }

    /// <summary>
    /// The manifest names the proprietary licence, and the LICENSE file of the repository is that licence.
    /// </summary>
    [Fact]
    public void Manifest_NamesTheProprietaryLicence()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        var licence = File.ReadAllText(RepositoryFiles.Path("LICENSE"));

        Assert.Equal("Proprietary", Text(manifest, "license"));
        Assert.Contains("proprietary property of Innovayse", licence, StringComparison.Ordinal);
    }

    /// <summary>
    /// The host range starts at a strict version that is the first host that ships the SDK 3.19.0 the
    /// plugin is built on, and an upper bound, when there is one, is a strict version that is not below it.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresAStrictHostVersionRange()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        var minimum = Text(manifest, "minHostVersion");
        var maximum = Text(manifest, "maxHostVersion");

        Assert.NotNull(minimum);
        Assert.Matches(StrictVersion, minimum!);
        var knowsTheSdkCapabilities = Version.Parse(minimum!) >= new Version(0, 12, 0);
        Assert.True(
            knowsTheSdkCapabilities,
            "SDK 3.19.0 is first shipped by host 0.12.0.");
        Assert.Equal("3.19.0", Text(manifest, "sdkPackageVersion"));
        if (maximum is not null)
        {
            Assert.Matches(StrictVersion, maximum);
            var notBelow = Version.Parse(maximum) >= Version.Parse(minimum!);
            Assert.True(notBelow, "maxHostVersion must not be below minHostVersion.");
        }
    }

    /// <summary>
    /// The manifest states its permissions: the list is present and holds only names the marketplace knows.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresItsPermissions()
    {
        using var manifest = RepositoryFiles.ReadManifest();

        var stated = manifest.RootElement.TryGetProperty("permissions", out var permissions);
        Assert.True(stated, "The manifest must state its permissions, even when it needs none.");
        Assert.Equal(JsonValueKind.Array, permissions.ValueKind);
        foreach (var permission in permissions.EnumerateArray())
        {
            Assert.Contains(permission.GetString() ?? string.Empty, KnownPermissions);
        }
    }

    /// <summary>The documentation link is https and the support link is https or mailto.</summary>
    [Fact]
    public void Manifest_LinksToDocumentationAndSupport()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        var documentation = Text(manifest, "documentationUrl");
        var support = Text(manifest, "supportUrl");

        Assert.NotNull(documentation);
        Assert.StartsWith("https://", documentation!, StringComparison.Ordinal);
        Assert.NotNull(support);
        var isHttps = support!.StartsWith("https://", StringComparison.Ordinal);
        var isMail = support.StartsWith("mailto:", StringComparison.Ordinal);
        Assert.True(isHttps || isMail, "supportUrl must be an https address or a mailto address.");
    }

    /// <summary>
    /// The project file declares the same version as the manifest, so the assembly and the package never disagree.
    /// </summary>
    [Fact]
    public void Project_DeclaresTheVersionOfTheManifest()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        var project = File.ReadAllText(RepositoryFiles.ProjectPath("Innovayse.Hostpanel.Plugins.HetznerCloud.csproj"));

        var declared = Regex.Match(project, "<Version>([^<]+)</Version>", RegexOptions.CultureInvariant);

        Assert.True(declared.Success, "The project file declares no <Version>.");
        Assert.Equal(Text(manifest, "version"), declared.Groups[1].Value);
    }

    /// <summary>
    /// The version the manifest declares is a strict version, and the changelog has a section for it, long enough for
    /// the marketplace to accept it as release notes.
    /// </summary>
    [Fact]
    public void Changelog_HasReleaseNotesForTheVersion()
    {
        using var manifest = RepositoryFiles.ReadManifest();
        var lines = ReadChangelogLines();

        var version = Text(manifest, "version");
        Assert.NotNull(version);
        Assert.Matches(StrictVersion, version!);
        var heading = "## [" + version + "]";
        var start = Array.FindIndex(lines, line => line.StartsWith(heading, StringComparison.Ordinal));
        Assert.True(start >= 0, "CHANGELOG.md has no section '" + heading + "'.");

        var section = lines.Skip(start + 1).TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal));
        var notes = string.Join('\n', section).Trim();

        Assert.InRange(notes.Length, MinNotesLength, MaxNotesLength);
    }
}
