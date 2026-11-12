using System.Net;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Infrastructure;

/// <summary>
/// The API client and the action waiter: addresses, authentication, paging, waiting, and what a failure reveals.
/// </summary>
public sealed class HetznerApiClientTests
{
    /// <summary>Gets the fake platform.</summary>
    private FakeHetznerCloud Cloud { get; } = new();

    /// <summary>Gets the logger the client writes to.</summary>
    private RecordingLogger<HetznerApiClientTests> Log { get; } = new();

    /// <summary>Gets the clock, which counts the pauses.</summary>
    private TestClock Clock { get; } = new(ProviderHarness.Now);

    /// <summary>Builds the client on the fake platform.</summary>
    /// <param name="token">The token to sign with.</param>
    /// <returns>The client.</returns>
    private HetznerApiClient Client(string token = FakeHetznerCloud.Token)
    {
        var endpoint = HetznerEndpoint.TryCreate(ProviderHarness.Server(token))!;
        return new HetznerApiClient(new HttpClient(Cloud, disposeHandler: false), endpoint, Clock, Log);
    }

    /// <summary>Builds the meta block of a list answer.</summary>
    /// <param name="nextPage">The next page, or <see langword="null"/> for the last page.</param>
    /// <returns>The block as the API gives it.</returns>
    private static Dictionary<string, object?> Pagination(object? nextPage)
    {
        var pagination = new Dictionary<string, object?> { ["next_page"] = nextPage };
        return new Dictionary<string, object?> { ["pagination"] = pagination };
    }

    /// <summary>Builds the answer of a call that started one action.</summary>
    /// <param name="status">The status word of the action.</param>
    /// <returns>The answer as the API gives it.</returns>
    private static Dictionary<string, object?> ActionAnswer(string status)
    {
        var action = new Dictionary<string, object?> { ["id"] = 1, ["status"] = status };
        return new Dictionary<string, object?> { ["action"] = action };
    }

    /// <summary>Every request goes to the saved host over HTTPS with the bearer token in the header only.</summary>
    [Fact]
    public async Task Requests_GoToTheSavedHostWithTheTokenInTheHeaderOnly()
    {
        var server = Cloud.AddServer("web-0142");

        await Client().GetServerAsync(server.Id, CancellationToken.None);

        var request = Cloud.Requests.Single();
        Assert.Equal("https", request.Scheme);
        Assert.Equal(ProviderHarness.Host, request.Host);
        Assert.Equal($"/v1/servers/{server.Id}", request.Path);
        Assert.Equal("Bearer " + FakeHetznerCloud.Token, request.Authorization);
        Assert.DoesNotContain(FakeHetznerCloud.Token, request.RawQuery + request.Path, StringComparison.Ordinal);
    }

    /// <summary>A change is sent as a JSON body, never in the address.</summary>
    [Fact]
    public async Task Changes_AreSentAsJsonBodies()
    {
        var server = Cloud.AddServer("web-0142");

        var labels = new Dictionary<string, string> { ["a"] = "b" };
        await Client().SetLabelsAsync(server.Id, labels, CancellationToken.None);

        var request = Cloud.Requests.Single();
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal(string.Empty, request.RawQuery);
        Assert.Equal("""{"labels":{"a":"b"}}""", request.Body);
    }

    /// <summary>
    /// A list that spans several pages is read to its end, following the platform's own page numbers.
    /// </summary>
    [Fact]
    public async Task ListImages_ManyPages_AreReadToTheEnd()
    {
        Cloud.Override = request =>
        {
            var page = int.Parse(request.Query["page"], System.Globalization.CultureInfo.InvariantCulture);
            var image = new Dictionary<string, object?>
            {
                ["name"] = $"image-{page}",
                ["description"] = $"Image {page}",
                ["deprecated"] = null,
            };
            var next = page < 3 ? (object)(page + 1) : null;
            return FakeHetznerCloud.Json(
                HttpStatusCode.OK,
                new Dictionary<string, object?>
                {
                    ["images"] = new[] { image },
                    ["meta"] = Pagination(next),
                });
        };

        var result = await Client().ListImagesAsync(CancellationToken.None);

        Assert.Equal(["image-1", "image-2", "image-3"], result.Value.Select(image => image.Id).ToArray());
        Assert.Equal(3, Cloud.Requests.Count);
    }

    /// <summary>
    /// A list whose next page does not move forward is not trusted: the call throws instead of looping.
    /// </summary>
    [Fact]
    public async Task ListImages_NextPageDoesNotAdvance_Throws()
    {
        Cloud.Override = _ => FakeHetznerCloud.Json(
            HttpStatusCode.OK,
            new Dictionary<string, object?>
            {
                ["images"] = Array.Empty<object>(),
                ["meta"] = Pagination(1),
            });

        await Assert.ThrowsAsync<HetznerApiException>(() => Client().ListImagesAsync(CancellationToken.None));

        Assert.Single(Cloud.Requests);
    }

    /// <summary>A list that never ends is cut off after the page limit.</summary>
    [Fact]
    public async Task ListImages_EndlessList_Throws()
    {
        Cloud.Override = request =>
        {
            var page = int.Parse(request.Query["page"], System.Globalization.CultureInfo.InvariantCulture);
            var answer = new Dictionary<string, object?>
            {
                ["images"] = Array.Empty<object>(),
                ["meta"] = Pagination(page + 1),
            };
            return FakeHetznerCloud.Json(HttpStatusCode.OK, answer);
        };

        await Assert.ThrowsAsync<HetznerApiException>(() => Client().ListImagesAsync(CancellationToken.None));

        Assert.Equal(HetznerPaging.MaxPages, Cloud.Requests.Count);
    }

    /// <summary>
    /// An answer that is not JSON, or lacks what the plugin needs, is thrown, and the exception names neither the body
    /// nor the token.
    /// </summary>
    /// <param name="body">The body of a 200 answer.</param>
    [Theory]
    [InlineData("<html>maintenance token tok-SAMPLE-0123456789abcdefghij</html>")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"server\":{\"id\":0,\"name\":\"x\"}}")]
    [InlineData("{}")]
    public async Task GetServer_UnusableAnswer_ThrowsWithoutTheBody(string body)
    {
        Cloud.Override = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.DoesNotContain("maintenance", thrown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeHetznerCloud.Token, thrown.Message, StringComparison.Ordinal);
        Assert.All(Log.Lines, line => Assert.DoesNotContain(FakeHetznerCloud.Token, line, StringComparison.Ordinal));
    }

    /// <summary>
    /// An answer whose length header is above the size limit is thrown without being read, and what is thrown names the
    /// call and the status only.
    /// </summary>
    [Fact]
    public async Task GetServer_AnswerLargerThanTheLimit_ThrowsWithoutTheBody()
    {
        var oversized = new string('x', HetznerLimits.MaxResponseBytes + 1);
        Cloud.Override = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(oversized) };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Contains("get server", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("200", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("too large", thrown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("xxx", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer with no length header, here one that never ends, is cut off at the size limit, so the plugin does not
    /// hold an unbounded body in memory.
    /// </summary>
    [Fact]
    public async Task GetServer_EndlessAnswerWithoutALength_IsCutOffAtTheLimit()
    {
        var endless = new StreamContent(new EndlessStream());
        Cloud.Override = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = endless };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Contains("too large", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A connection that breaks in the middle of an answer is thrown as an unreachable platform, with no inner
    /// exception and no transport text in the message or the log.
    /// </summary>
    [Fact]
    public async Task GetServer_BodyBreaksMidRead_ThrowsUnreachableWithoutTransportText()
    {
        var broken = new StreamContent(new FailingStream());
        Cloud.Override = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = broken };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Equal(HetznerApiProblem.Unreachable, thrown.Problem);
        Assert.Null(thrown.InnerException);
        Assert.DoesNotContain("api.hetzner.cloud", thrown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("api.hetzner.cloud", thrown.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Log.Lines, line => line.Contains("api.hetzner.cloud", StringComparison.Ordinal));
        Assert.DoesNotContain(Log.Lines, line => line.Contains(FailingStream.Failure, StringComparison.Ordinal));
    }

    /// <summary>
    /// A call the client's own timeout cuts off, while the caller did not cancel, is thrown as a timeout, not as a
    /// cancellation.
    /// </summary>
    [Fact]
    public async Task GetServer_ClientTimeout_ThrowsTimedOut()
    {
        Cloud.Override = _ => throw new TaskCanceledException("The request timed out for api.hetzner.cloud.");

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Equal(HetznerApiProblem.TimedOut, thrown.Problem);
        Assert.Null(thrown.InnerException);
        Assert.DoesNotContain("api.hetzner.cloud", thrown.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Log.Lines, line => line.Contains("api.hetzner.cloud", StringComparison.Ordinal));
    }

    /// <summary>An error answer larger than the limit is thrown too, instead of being read to find its code.</summary>
    [Fact]
    public async Task GetServer_ErrorAnswerLargerThanTheLimit_Throws()
    {
        var oversized = new StringContent(new string('x', HetznerLimits.MaxResponseBytes + 1));
        Cloud.Override = _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = oversized };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Contains("404", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("too large", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>The exception of an unexpected answer carries the code only when it is a plain identifier.</summary>
    [Fact]
    public async Task UnexpectedAnswer_ExceptionCarriesOnlyAPlainCode()
    {
        Cloud.Override = _ => FakeHetznerCloud.Error(HttpStatusCode.TooManyRequests, "rate_limit_exceeded");
        var plain = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Cloud.Override = _ => FakeHetznerCloud.Error(HttpStatusCode.TooManyRequests, "Server web-0142 is slow");
        var odd = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Contains("429", plain.Message, StringComparison.Ordinal);
        Assert.Contains("rate_limit_exceeded", plain.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("web-0142", odd.Message, StringComparison.Ordinal);
    }

    /// <summary>An action is read until it succeeds, pausing between the reads.</summary>
    [Fact]
    public async Task PowerOff_ActionNeedsSeveralReads_WaitsForIt()
    {
        var server = Cloud.AddServer("web-0142");
        Cloud.ActionPolls = 3;

        var result = await Client().PowerOffAsync(server.Id, CancellationToken.None);

        Assert.Null(result.Failure);
        Assert.Equal(3, Clock.Pauses);
        Assert.Equal(
            3,
            Cloud.Requests.Count(
                request => request.Method == HttpMethod.Get && request.Path.StartsWith(
                    "/v1/actions/",
                    StringComparison.Ordinal)));
    }

    /// <summary>An action that ends in an error is thrown with its plain code and nothing else.</summary>
    [Fact]
    public async Task PowerOff_ActionError_ThrowsWithItsCode()
    {
        var server = Cloud.AddServer("web-0142");
        Cloud.ActionError = "action_failed";

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().PowerOffAsync(server.Id, CancellationToken.None));

        Assert.Contains("action_failed", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>An action whose status the plugin does not know is thrown, not read as success.</summary>
    [Fact]
    public async Task PowerOff_UnknownActionStatus_Throws()
    {
        var server = Cloud.AddServer("web-0142");
        Cloud.Override = request => request.Path.EndsWith("/poweroff", StringComparison.Ordinal)
            ? FakeHetznerCloud.Json(HttpStatusCode.Created, ActionAnswer("paused"))
            : null;

        await Assert.ThrowsAsync<HetznerApiException>(() => Client().PowerOffAsync(server.Id, CancellationToken.None));
    }

    /// <summary>A call that starts an action but answers none is thrown.</summary>
    [Fact]
    public async Task PowerOff_AnswerWithoutAnAction_Throws()
    {
        var server = Cloud.AddServer("web-0142");
        Cloud.Override = request => request.Path.EndsWith("/poweroff", StringComparison.Ordinal)
            ? FakeHetznerCloud.Json(HttpStatusCode.Created, new Dictionary<string, object?>())
            : null;

        await Assert.ThrowsAsync<HetznerApiException>(() => Client().PowerOffAsync(server.Id, CancellationToken.None));
    }

    /// <summary>A console answer without a usable address or password is thrown.</summary>
    [Fact]
    public async Task RequestConsole_NoUsableAddress_Throws()
    {
        var server = Cloud.AddServer("web-0142");
        var consoleAnswer = new Dictionary<string, object?>
        {
            ["wss_url"] = "https://not-a-socket.example.test",
            ["password"] = "x",
        };
        Cloud.Override = request => request.Path.EndsWith("/request_console", StringComparison.Ordinal)
            ? FakeHetznerCloud.Json(HttpStatusCode.Created, consoleAnswer)
            : null;

        await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().RequestConsoleAsync(server.Id, CancellationToken.None));
    }

    /// <summary>A server answered without its server type is thrown instead of being guessed.</summary>
    [Fact]
    public async Task GetServer_WithoutServerType_Throws()
    {
        var server = new Dictionary<string, object?> { ["id"] = 5, ["name"] = "x", ["status"] = "running" };
        var answer = new Dictionary<string, object?> { ["server"] = server };
        Cloud.Override = _ => FakeHetznerCloud.Json(HttpStatusCode.OK, answer);

        await Assert.ThrowsAsync<HetznerApiException>(() => Client().GetServerAsync(5, CancellationToken.None));
    }

    /// <summary>A server is mapped completely: status, plan, labels, addresses and sizes.</summary>
    [Fact]
    public async Task GetServer_MapsTheServer()
    {
        var server = Cloud.AddServer("web-0142", "off", 42, "cx32");

        var result = await Client().GetServerAsync(server.Id, CancellationToken.None);

        var mapped = result.Value;
        Assert.Equal(HetznerServerStatus.Off, mapped.Status);
        Assert.Equal("cx32", mapped.PlanName);
        Assert.Equal("42", mapped.Labels["hostpanel-service"]);
        Assert.Equal(80L * 1_073_741_824, mapped.DiskBytes);
        Assert.Equal(8L * 1_073_741_824, mapped.MemoryBytes);
        Assert.Equal($"2001:db8:{server.Id}::1", mapped.Ipv6Address);
    }

    /// <summary>The platform's own refusals come back as failures, not exceptions.</summary>
    [Fact]
    public async Task GetServer_MissingServer_IsNotFoundAndWrongTokenIsAccessDenied()
    {
        var missing = await Client().GetServerAsync(31337, CancellationToken.None);
        var denied = await Client("wrong-token").GetServerAsync(31337, CancellationToken.None);

        Assert.Equal(HetznerFailure.NotFound, missing.Failure);
        Assert.Equal(HetznerFailure.AccessDenied, denied.Failure);
        Assert.Contains(Log.Lines, line => line.Contains("401", StringComparison.Ordinal));
    }

    /// <summary>An error answer's message is never kept: neither the exception nor the log holds it.</summary>
    [Fact]
    public async Task ErrorMessage_IsNeverKept()
    {
        Cloud.Override = _ => FakeHetznerCloud.Error(HttpStatusCode.Forbidden, "forbidden", "ECHOED-MESSAGE-TEXT");

        var result = await Client().GetServerAsync(1, CancellationToken.None);

        Assert.Equal(HetznerFailure.AccessDenied, result.Failure);
        Assert.All(Log.Lines, line => Assert.DoesNotContain("ECHOED-MESSAGE-TEXT", line, StringComparison.Ordinal));
    }

    /// <summary>The plain JSON defaults hold: a number in a string is not read as a number.</summary>
    [Fact]
    public async Task GetServer_NumberInAString_IsNotRead()
    {
        Cloud.Override = _ => FakeHetznerCloud.Json(
            HttpStatusCode.OK,
            new { server = new { id = "1042", name = "web-0142", server_type = new { name = "cx22" } } });

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1042, CancellationToken.None));

        Assert.Equal(HetznerApiProblem.InvalidAnswer, thrown.Problem);
    }

    /// <summary>The plain JSON defaults hold: a member written in another letter case is not read.</summary>
    /// <param name="body">A valid server answer in which one name is cased differently.</param>
    [Theory]
    [InlineData("{\"Server\":{\"id\":1042,\"name\":\"web-0142\",\"server_type\":{\"name\":\"cx22\"}}}")]
    [InlineData("{\"server\":{\"ID\":1042,\"name\":\"web-0142\",\"server_type\":{\"name\":\"cx22\"}}}")]
    [InlineData("{\"server\":{\"id\":1042,\"Name\":\"web-0142\",\"server_type\":{\"name\":\"cx22\"}}}")]
    [InlineData("{\"server\":{\"id\":1042,\"name\":\"web-0142\",\"server_type\":{\"NAME\":\"cx22\"}}}")]
    public async Task GetServer_DifferentlyCasedName_IsNotRead(string body)
    {
        Cloud.Override = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1042, CancellationToken.None));

        Assert.Equal(HetznerApiProblem.InvalidAnswer, thrown.Problem);
    }

    /// <summary>The same valid answer, written with the platform's names and numbers, is read.</summary>
    [Fact]
    public async Task GetServer_ExactNames_IsRead()
    {
        Cloud.Override = _ => FakeHetznerCloud.Json(
            HttpStatusCode.OK,
            new { server = new { id = 1042, name = "web-0142", server_type = new { name = "cx22" } } });

        var result = await Client().GetServerAsync(1042, CancellationToken.None);

        Assert.Equal("web-0142", result.Value.Name);
    }

    /// <summary>
    /// An answer that finally came from another host, scheme or port is thrown, whatever it says, so a redirect can
    /// never make the plugin act on a stranger's not found.
    /// </summary>
    /// <param name="address">The address the answer finally came from.</param>
    [Theory]
    [InlineData("https://other.example.test/v1/servers/1")]
    [InlineData("http://api.hetzner.cloud/v1/servers/1")]
    [InlineData("https://api.hetzner.cloud:8443/v1/servers/1")]
    public async Task GetServer_AnswerFromAnotherAddress_Throws(string address)
    {
        Cloud.Override = _ =>
        {
            var answer = FakeHetznerCloud.Error(HttpStatusCode.NotFound, HetznerErrors.NotFoundCode);
            answer.RequestMessage = new HttpRequestMessage(HttpMethod.Get, address);
            return answer;
        };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Equal(HetznerApiProblem.ForeignAddress, thrown.Problem);
        Assert.DoesNotContain("other.example.test", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>An answer that names no request address is not trusted either.</summary>
    [Fact]
    public async Task GetServer_AnswerWithoutARequestAddress_Throws()
    {
        Cloud.Override = _ =>
        {
            var answer = FakeHetznerCloud.Json(HttpStatusCode.OK, new { });
            answer.RequestMessage = new HttpRequestMessage();
            return answer;
        };

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Equal(HetznerApiProblem.ForeignAddress, thrown.Problem);
    }

    /// <summary>A rate limit and a fault of the platform are thrown with their own kind.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">
    /// The error code, or <see langword="null"/> for a body that is not the platform's error.
    /// </param>
    /// <param name="expected">The kind of problem.</param>
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limit_exceeded", HetznerApiProblem.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, "server_error", HetznerApiProblem.ServerError)]
    [InlineData(HttpStatusCode.BadGateway, null, HetznerApiProblem.ServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "unavailable", HetznerApiProblem.ServerError)]
    [InlineData(HttpStatusCode.Locked, "locked", HetznerApiProblem.Locked)]
    [InlineData(HttpStatusCode.BadRequest, "invalid_input", HetznerApiProblem.Unexpected)]
    public async Task GetServer_TransientAnswer_ThrowsWithItsKind(
        HttpStatusCode status,
        string? code,
        HetznerApiProblem expected)
    {
        Cloud.Override = _ => code is null
            ? new HttpResponseMessage(status) { Content = new StringContent("<html>bad gateway</html>") }
            : FakeHetznerCloud.Error(status, code);

        var thrown = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(1, CancellationToken.None));

        Assert.Equal(expected, thrown.Problem);
    }

    /// <summary>An answer that is not JSON, and an action that fails or never ends, have kinds of their own.</summary>
    [Fact]
    public async Task Failures_OfTheAnswerAndOfTheAction_HaveTheirOwnKind()
    {
        var server = Cloud.AddServer("web-0142");
        Cloud.Override = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html/>") };
        var invalid = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().GetServerAsync(server.Id, CancellationToken.None));
        Cloud.Override = null;

        Cloud.ActionError = "action_failed";
        var failed = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().PowerOffAsync(server.Id, CancellationToken.None));
        Cloud.ActionError = null;

        Cloud.ActionPolls = int.MaxValue;
        var timedOut = await Assert.ThrowsAsync<HetznerApiException>(
            () => Client().PowerOffAsync(server.Id, CancellationToken.None));

        Assert.Equal(HetznerApiProblem.InvalidAnswer, invalid.Problem);
        Assert.Equal(HetznerApiProblem.ActionFailed, failed.Problem);
        Assert.Equal(HetznerApiProblem.ActionTimedOut, timedOut.Problem);
    }

    /// <summary>
    /// The plugin pauses two seconds before it reads a running action again: the read does not happen a moment before
    /// the interval has passed on the clock, and happens once it has.
    /// </summary>
    [Fact]
    public async Task PowerOff_RunningAction_IsReadAgainOnlyAfterTheInterval()
    {
        var server = Cloud.AddServer("web-0142");
        Clock.AdvanceAtOnce = false;

        var call = Client().PowerOffAsync(server.Id, CancellationToken.None);
        while (Clock.Pauses == 0)
        {
            await Task.Yield();
        }

        Clock.Advance(TimeSpan.FromSeconds(2) - TimeSpan.FromMilliseconds(1));
        await Task.Yield();
        Assert.False(call.IsCompleted);
        Assert.Equal(0, ActionReads());

        Clock.Advance(TimeSpan.FromMilliseconds(1));
        var result = await call;

        Assert.Null(result.Failure);
        Assert.Equal(1, ActionReads());
        Assert.Equal(1, Clock.Pauses);
        Assert.Equal(TimeSpan.FromSeconds(2), Clock.GetUtcNow() - ProviderHarness.Now);
    }

    /// <summary>Counts the reads of an action the fake has served.</summary>
    /// <returns>How many reads.</returns>
    private int ActionReads()
    {
        return Cloud.Requests.Count(
            request => request.Method == HttpMethod.Get
                && request.Path.StartsWith("/v1/actions/", StringComparison.Ordinal));
    }

    /// <summary>
    /// The plugin reads a 3xx answer as it is and never follows it, so it relies on a client that does not follow
    /// redirects; the SDK contract proves that the kind of client a host hands out returns the redirect untouched.
    /// </summary>
    /// <returns>A task that finishes when the check has run.</returns>
    [Fact]
    public async Task Transport_Client_DoesNotFollowARedirect()
    {
        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }));
    }
}
