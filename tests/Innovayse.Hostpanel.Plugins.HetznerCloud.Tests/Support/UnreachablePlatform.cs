namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

/// <summary>A platform that cannot be reached: every request fails the way a refused connection does.</summary>
internal sealed class UnreachablePlatform : HttpMessageHandler
{
    /// <summary>Fails the request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="HttpRequestException">Always.</exception>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        throw new HttpRequestException("connection refused by api.hetzner.example.test:443");
    }
}
