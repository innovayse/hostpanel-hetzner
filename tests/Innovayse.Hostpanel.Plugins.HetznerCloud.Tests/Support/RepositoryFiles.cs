using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

/// <summary>
/// What the repository tests read from the working tree: its root, its manifest and the size of its pictures (WebP and
/// PNG).
/// </summary>
internal static class RepositoryFiles
{
    /// <summary>The folder of the plugin project below the repository root.</summary>
    private static readonly string[] ProjectFolder = ["src", "Innovayse.Hostpanel.Plugins.HetznerCloud"];

    /// <summary>The eight bytes every PNG file starts with.</summary>
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// The shortest PNG header the size can be read from, in bytes: the signature, the length and name of the first
    /// chunk, the width and the height.
    /// </summary>
    private const int MinimumPngBytes = 24;

    /// <summary>
    /// Finds the repository root: the nearest folder above the test output that holds a solution file.
    /// </summary>
    /// <returns>The repository root folder.</returns>
    public static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>Builds a path below the repository root.</summary>
    /// <param name="parts">The folders and the file name.</param>
    /// <returns>The absolute path.</returns>
    public static string Path(params string[] parts)
    {
        return System.IO.Path.Combine([Root(), .. parts]);
    }

    /// <summary>Builds a path below the plugin project folder.</summary>
    /// <param name="parts">The folders and the file name.</param>
    /// <returns>The absolute path.</returns>
    public static string ProjectPath(params string[] parts)
    {
        return Path([.. ProjectFolder, .. parts]);
    }

    /// <summary>Reads the manifest as written in the repository.</summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    public static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(File.ReadAllText(ProjectPath("plugin.json")));
    }

    /// <summary>Reads the pixel size of a WebP image from its header.</summary>
    /// <param name="bytes">The file content.</param>
    /// <returns>
    /// The width and height, or <see langword="null"/> when the content is not a lossy or lossless WebP image.
    /// </returns>
    public static (int Width, int Height)? WebpSize(byte[] bytes)
    {
        var isRiff = bytes.Length >= 30 && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF";
        if (!isRiff || Encoding.ASCII.GetString(bytes, 8, 4) != "WEBP")
        {
            return null;
        }

        var chunk = Encoding.ASCII.GetString(bytes, 12, 4);
        if (chunk == "VP8 ")
        {
            return (BitConverter.ToUInt16(bytes, 26) & 0x3FFF, BitConverter.ToUInt16(bytes, 28) & 0x3FFF);
        }

        if (chunk == "VP8L")
        {
            var bits = BitConverter.ToUInt32(bytes, 21);
            return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        if (chunk == "VP8X")
        {
            var width = (bytes[24] | (bytes[25] << 8) | (bytes[26] << 16)) + 1;
            var height = (bytes[27] | (bytes[28] << 8) | (bytes[29] << 16)) + 1;
            return (width, height);
        }

        return null;
    }

    /// <summary>Reads the pixel size of a PNG image from its header.</summary>
    /// <param name="bytes">The file content.</param>
    /// <returns>The width and height, or null when the content is not a PNG image.</returns>
    public static (int Width, int Height)? PngSize(byte[] bytes)
    {
        if (bytes.Length < MinimumPngBytes
            || !bytes.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature)
            || Encoding.ASCII.GetString(bytes, 12, 4) != "IHDR")
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
        return (width, height);
    }
}
