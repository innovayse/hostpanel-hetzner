namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// The rule for a server name. Hetzner Cloud uses the name as the host name of the server, so it must be a valid host
/// name.
/// The plugin accepts the lower case subset: dot separated labels of lower case letters, digits and hyphens, none
/// starting
/// or ending with a hyphen, each at most 63 characters and the whole name at most 253. Anything else is refused before
/// a
/// request is sent.
/// </summary>
public static class HetznerNames
{
    /// <summary>The most characters a whole name may have.</summary>
    public const int MaxLength = 253;

    /// <summary>The most characters one dot separated label may have.</summary>
    public const int MaxLabelLength = 63;

    /// <summary>The character that separates the labels of a name.</summary>
    private const char LabelSeparator = '.';

    /// <summary>The hyphen, allowed inside a label but not at its ends.</summary>
    private const char Hyphen = '-';

    /// <summary>Tells whether a name is acceptable.</summary>
    /// <param name="name">The name the host chose, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the name follows the rule.</returns>
    public static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxLength)
        {
            return false;
        }

        return name.Split(LabelSeparator).All(IsValidLabel);
    }

    /// <summary>Tells whether one dot separated label is acceptable.</summary>
    /// <param name="label">The label.</param>
    /// <returns><see langword="true"/> when the label follows the rule.</returns>
    private static bool IsValidLabel(string label)
    {
        if (label.Length is 0 or > MaxLabelLength || label[0] == Hyphen || label[^1] == Hyphen)
        {
            return false;
        }

        return label.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or Hyphen);
    }
}
