using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>
/// Sends one call on the client the host's transport provides and reads its answer. A success is the
/// JSON the caller asked for. An error answer is decided from its HTTP status and its short code
/// alone (<see cref="HetznerErrors.Classify"/>): a clear, final refusal comes back as a failure,
/// everything else (a rate limit, a locked server, a server error, a body that is not the platform's
/// JSON) is thrown. It logs the label of the call and the HTTP status, and nothing the platform said.
/// </summary>
internal sealed class HetznerSender
{
    /// <summary>The media type the plugin asks the platform to answer in and sends.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>How the plugin reads and writes JSON; the wire names are pinned on the Wire records.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the API answers and the token the requests are signed with.</summary>
    private readonly HetznerEndpoint _endpoint;

    /// <summary>Structured logger; it never receives the token, a name or the platform's text.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the sender.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the API answers and the token to sign with.</param>
    /// <param name="logger">Structured logger.</param>
    public HetznerSender(HttpClient http, HetznerEndpoint endpoint, ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _logger = logger;
    }

    /// <summary>Sends a call and reads the JSON it answers.</summary>
    /// <typeparam name="TWire">The shape of the answer.</typeparam>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The answer, or a clear, final refusal.</returns>
    /// <exception cref="HetznerApiException">
    /// The platform answered something that leaves the outcome unknown.
    /// </exception>
    public async Task<HetznerResult<TWire>> SendAsync<TWire>(HetznerCall call, CancellationToken ct)
        where TWire : class
    {
        using var message = new HttpRequestMessage(call.Method, _endpoint.Resolve(call.Path, call.Query));
        message.Headers.Authorization = _endpoint.Authorization();
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        if (call.Body is { } body)
        {
            message.Content = JsonContent.Create(body, body.GetType(), null, Json);
        }

        using var response = await _http.SendAsync(message, ct);
        var status = (int)response.StatusCode;
        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode)
        {
            return HetznerResult<TWire>.Accept(Read<TWire>(call, status, text));
        }

        var code = ReadErrorCode(text);
        if (HetznerErrors.Classify(status, code) is { } failure)
        {
            _logger.LogWarning("Hetzner Cloud {Operation} was refused (HTTP {Status}).", call.Operation, status);
            return HetznerResult<TWire>.Fail(failure);
        }

        var known = HetznerErrors.SafeCode(code);
        var problem = known is null ? "unexpected answer" : $"unexpected answer ({known})";
        throw new HetznerApiException(call.Operation, status, problem);
    }

    /// <summary>Reads the JSON of a successful answer.</summary>
    /// <typeparam name="TWire">The shape of the answer.</typeparam>
    /// <param name="call">The call it answers.</param>
    /// <param name="status">The HTTP status.</param>
    /// <param name="text">The body.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="HetznerApiException">The body is not the expected JSON.</exception>
    private static TWire Read<TWire>(HetznerCall call, int status, string text)
        where TWire : class
    {
        try
        {
            return JsonSerializer.Deserialize<TWire>(text, Json)
                ?? throw new HetznerApiException(call.Operation, status, "the answer is empty");
        }
        catch (JsonException)
        {
            throw new HetznerApiException(call.Operation, status, "the answer is not the expected JSON");
        }
    }

    /// <summary>Reads the short error code of an error answer.</summary>
    /// <param name="text">The body, which may be anything: a proxy can answer in its own words.</param>
    /// <returns>The code, or <see langword="null"/> when the body is not the platform's error shape.</returns>
    private static string? ReadErrorCode(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<HetznerErrorEnvelopeWire>(text, Json)?.Error?.Code;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
