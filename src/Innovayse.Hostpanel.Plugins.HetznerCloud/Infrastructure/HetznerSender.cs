using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>
/// Sends one call on the client the host's transport provides and reads its answer. A success is the JSON the caller
/// asked for. An error answer is decided from its HTTP status and its short code alone
/// (<see cref="HetznerErrors.Classify"/>): a clear, final refusal comes back as a failure, everything else (a rate
/// limit, a locked server, a server error, a body that is not the platform's JSON, a platform that cannot be reached
/// or does not answer in time) is thrown, with no inner exception because the message of a transport fault names the
/// host. It logs the label of the call and the HTTP status or the type of the fault, and nothing the platform said.
/// </summary>
internal sealed class HetznerSender
{
    /// <summary>The media type the plugin asks the platform to answer in and sends.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The bytes read from an answer at a time.</summary>
    private const int ChunkBytes = 16 * 1024;

    /// <summary>
    /// How the plugin reads and writes JSON: the plain defaults, so a name must match its Wire record exactly and a
    /// number in a string is not a number. The wire names are pinned on the Wire records.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new();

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

        int status;
        string text;
        bool succeeded;
        try
        {
            // Headers only: the client would otherwise buffer the whole body, with no limit, before the plugin sees it.
            using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
            // The client follows redirects, so the answer can come from another host: it is trusted only from the API.
            if (!HetznerEndpoint.IsApiAddress(response.RequestMessage?.RequestUri))
            {
                throw new HetznerApiException(
                    HetznerApiProblem.ForeignAddress,
                    call.Operation,
                    (int)response.StatusCode,
                    "the answer did not come from the API");
            }

            status = (int)response.StatusCode;
            succeeded = response.IsSuccessStatusCode;
            text = await ReadBodyAsync(call, response, ct);
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            // The caller did not cancel, so the client's own timeout fired: the outcome is unknown, not cancelled.
            _logger.LogWarning(
                "Hetzner Cloud {Operation} timed out ({Reason}).",
                call.Operation,
                exception.GetType().Name);
            throw new HetznerApiException(
                HetznerApiProblem.TimedOut,
                call.Operation,
                "the platform did not answer in time");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            // The message and the inner exceptions of a transport fault name the host and the port, so none is kept
            // and only the type of the fault is logged.
            _logger.LogWarning(
                "Hetzner Cloud {Operation} could not reach the platform ({Reason}).",
                call.Operation,
                exception.GetType().Name);
            throw new HetznerApiException(
                HetznerApiProblem.Unreachable,
                call.Operation,
                "the platform could not be reached");
        }

        if (succeeded)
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
        throw new HetznerApiException(HetznerErrors.ProblemOf(status), call.Operation, status, problem);
    }

    /// <summary>Reads the JSON of a successful answer.</summary>
    /// <typeparam name="TWire">The shape of the answer.</typeparam>
    /// <param name="call">The call it answers.</param>
    /// <param name="status">The HTTP status.</param>
    /// <param name="text">The body.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="HetznerApiException">The body is empty, or is not the expected JSON.</exception>
    private static TWire Read<TWire>(HetznerCall call, int status, string text)
        where TWire : class
    {
        TWire? wire;
        try
        {
            wire = JsonSerializer.Deserialize<TWire>(text, Json);
        }
        catch (JsonException)
        {
            wire = null;
        }

        // An empty body, the JSON null and text that is not JSON are one problem for the caller: the answer is not the
        // platform's, so the outcome of the call is unknown.
        return wire ?? throw new HetznerApiException(
            HetznerApiProblem.InvalidAnswer,
            call.Operation,
            status,
            "the answer is not the expected JSON");
    }

    /// <summary>
    /// Reads the body of an answer, at most <see cref="HetznerLimits.MaxResponseBytes"/> bytes, so a hostile or broken
    /// peer cannot make the plugin hold an unbounded body in memory.
    /// </summary>
    /// <param name="call">The call it answers.</param>
    /// <param name="response">The answer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body as text.</returns>
    /// <exception cref="HetznerApiException">The body is larger than the limit.</exception>
    private static async Task<string> ReadBodyAsync(
        HetznerCall call,
        HttpResponseMessage response,
        CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > HetznerLimits.MaxResponseBytes)
        {
            throw TooLarge(call, response);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var body = new MemoryStream();
        var chunk = new byte[ChunkBytes];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            // The header can be missing or false, so the bytes are counted as they arrive.
            if (body.Length + read > HetznerLimits.MaxResponseBytes)
            {
                throw TooLarge(call, response);
            }

            body.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)body.Length);
    }

    /// <summary>Builds the exception for an answer that is larger than the plugin reads.</summary>
    /// <param name="call">The call it answers.</param>
    /// <param name="response">The answer.</param>
    /// <returns>The exception, naming the call and the HTTP status only.</returns>
    private static HetznerApiException TooLarge(HetznerCall call, HttpResponseMessage response)
    {
        return new HetznerApiException(
            HetznerApiProblem.InvalidAnswer,
            call.Operation,
            (int)response.StatusCode,
            "the answer is too large to read");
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
