using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>Reading the status words of an image.</summary>
public sealed class HetznerImageStatusesTests
{
    /// <summary>The three words of the platform are read exactly.</summary>
    /// <param name="word">The status word.</param>
    /// <param name="expected">The status it means.</param>
    [Theory]
    [InlineData("creating", HetznerImageStatus.Creating)]
    [InlineData("available", HetznerImageStatus.Available)]
    [InlineData("unavailable", HetznerImageStatus.Unavailable)]
    public void Parse_KnownWord_IsTheStatus(string word, HetznerImageStatus expected)
    {
        Assert.Equal(expected, HetznerImageStatuses.Parse(word));
    }

    /// <summary>A word the plugin does not know, a different case and a missing word are all unknown.</summary>
    /// <param name="word">The status word, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Available")]
    [InlineData("deleting")]
    public void Parse_OtherWord_IsUnknown(string? word)
    {
        Assert.Equal(HetznerImageStatus.Unknown, HetznerImageStatuses.Parse(word));
    }
}
