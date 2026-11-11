using System.Text;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// A root password Hetzner Cloud generated. It is a secret: the generated <c>ToString</c> prints it masked, so a log
/// line or a
/// failed assertion cannot leak it.
/// </summary>
/// <param name="Value">
/// The password, or <see langword="null"/> when the platform generated none (for example when a key was given).
/// </param>
public sealed record HetznerRootPassword(string? Value)
{
    /// <summary>The text that stands for a secret in a printed record.</summary>
    private const string Mask = "***";

    /// <summary>
    /// Prints the record without its secret member, so the generated <c>ToString</c> never reveals it.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Value = ").Append(Value is null ? "null" : Mask);
        return true;
    }
}
