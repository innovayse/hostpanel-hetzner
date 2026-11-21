using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// The choices a server is created with. The operator's settings of the plugin are the default of every server, and the
/// product options of one product win over them. Every one of them is optional, so a plugin saved before a setting
/// existed keeps behaving as it did.
/// </summary>
/// <param name="Location">
/// The name of the location new servers are created in, for example <c>fsn1</c>, or <see langword="null"/> to let
/// Hetzner Cloud choose.
/// </param>
/// <param name="FirewallId">
/// The id of the firewall every new server is put behind, or <see langword="null"/> for none.
/// </param>
/// <param name="NetworkId">
/// The id of the private network every new server is attached to, or <see langword="null"/> for none.
/// </param>
/// <param name="Backups">
/// Whether the automatic daily backup is switched on for every new server; <see langword="false"/> unless a product
/// option asks for it, because the backup is billed.
/// </param>
public sealed record HetznerSettings(string? Location, long? FirewallId, long? NetworkId, bool Backups = false)
{
    /// <summary>The most characters a location name may have.</summary>
    public const int MaxLocationLength = 32;

    /// <summary>The hyphen, allowed inside a location name.</summary>
    private const char Hyphen = '-';

    /// <summary>Reads the settings from the raw text the host stored.</summary>
    /// <param name="location">The location setting, or <see langword="null"/> or empty for none.</param>
    /// <param name="firewallId">The firewall id, or <see langword="null"/> or empty for none.</param>
    /// <param name="networkId">The network id, or <see langword="null"/> or empty for none.</param>
    /// <returns>
    /// The settings, or <see langword="null"/> when the location is not a lower case name or an id is not a positive
    /// whole number, so a half understood configuration never reaches the platform.
    /// </returns>
    public static HetznerSettings? Read(string? location, string? firewallId, string? networkId)
    {
        if (!TryLocation(location, out var name)
            || !TryId(firewallId, out var firewall)
            || !TryId(networkId, out var network))
        {
            return null;
        }

        return new HetznerSettings(name, firewall, network);
    }

    /// <summary>Applies the product options of one product on top of these settings.</summary>
    /// <param name="options">
    /// The product options the host stored, keyed by <see cref="HetznerOptionKeys"/>, or <see langword="null"/> for
    /// none.
    /// A key the plugin does not know is ignored, and an empty value means the option is not set.
    /// </param>
    /// <returns>
    /// The settings with every option that is set in place of the setting of the same name, or <see langword="null"/>
    /// when an option holds a value the same rules as the settings do not accept, so a half understood product never
    /// reaches the platform.
    /// </returns>
    public HetznerSettings? WithOptions(IReadOnlyDictionary<string, string>? options)
    {
        if (options is null)
        {
            return this;
        }

        var location = Location;
        var firewall = FirewallId;
        var network = NetworkId;
        var backups = Backups;
        var valid = (!IsSet(options, HetznerOptionKeys.Location, out var locationText)
                || TryLocation(locationText, out location))
            && (!IsSet(options, HetznerOptionKeys.FirewallId, out var firewallText)
                || TryId(firewallText, out firewall))
            && (!IsSet(options, HetznerOptionKeys.NetworkId, out var networkText)
                || TryId(networkText, out network))
            && (!IsSet(options, HetznerOptionKeys.Backups, out var backupsText)
                || bool.TryParse(backupsText.Trim(), out backups));
        return valid ? new HetznerSettings(location, firewall, network, backups) : null;
    }

    /// <summary>Reads one option and tells whether the product set it.</summary>
    /// <param name="options">The product options.</param>
    /// <param name="key">The name of the option.</param>
    /// <param name="text">The value, or an empty text when the option is not set.</param>
    /// <returns><see langword="true"/> when the option is present and not empty.</returns>
    private static bool IsSet(IReadOnlyDictionary<string, string> options, string key, out string text)
    {
        text = options.TryGetValue(key, out var value) ? value : string.Empty;
        return !string.IsNullOrWhiteSpace(text);
    }

    /// <summary>Reads the location setting.</summary>
    /// <param name="text">The stored text.</param>
    /// <param name="location">The location name, or <see langword="null"/> for none.</param>
    /// <returns>
    /// <see langword="true"/> when the text is empty or holds lower case letters, digits and hyphens only, which can
    /// never change the body of a request.
    /// </returns>
    private static bool TryLocation(string? text, out string? location)
    {
        location = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var trimmed = text.Trim();
        var isName = trimmed.Length <= MaxLocationLength
            && trimmed.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or Hyphen);
        location = isName ? trimmed : null;
        return isName;
    }

    /// <summary>
    /// Reads an id setting. The host stores a number setting as text and may write a whole number with a zero
    /// fraction, so <c>4711</c> and <c>4711.0</c> both read as 4711.
    /// </summary>
    /// <param name="text">The stored text.</param>
    /// <param name="id">The id, or <see langword="null"/> for none.</param>
    /// <returns>
    /// <see langword="true"/> when the text is empty or is a positive whole number, with or without a zero fraction.
    /// </returns>
    private static bool TryId(string? text, out long? id)
    {
        id = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var parsed = decimal.TryParse(
                text.Trim(),
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var value)
            && value > 0
            && value <= long.MaxValue
            && value == decimal.Truncate(value);
        id = parsed ? (long)value : null;
        return parsed;
    }
}
