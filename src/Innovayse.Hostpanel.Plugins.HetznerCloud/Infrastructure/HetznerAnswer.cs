namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>The successful answer of one call, as it came from the platform.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Text">The body, which is empty for a call that answers no content.</param>
internal sealed record HetznerAnswer(int Status, string Text);
