using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>
/// Sends one call on the client the host's transport provides and reads its answer, with <see cref="PluginHttp"/>
/// bounding the headers and the body by a deadline and the body by a size, and checking where the answer came from. A
/// success is the JSON the caller asked for. An error answer is decided from its HTTP status and its short code alone
/// (<see cref="HetznerErrors.Classify"/>): a clear, final refusal comes back as a failure, everything else (a rate
/// limit, a locked server, a server error, a body that is not the platform's JSON, a platform that cannot be reached
/// or does not answer in time) is thrown, with no inner exception because the message of a transport fault names the
/// host. It logs the label of the call and the HTTP status or the type of the fault, and nothing the platform said.
/// </summary>
internal sealed class HetznerSender
{
    /// <summary>The media type the plugin asks the platform to answer in and sends.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>
    /// How the plugin reads and writes JSON: the plain defaults, so a name must match its Wire record exactly and a
    /// number in a string is not a number. The wire names are pinned on the Wire records.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new();

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _client;

    /// <summary>Sends a request under a deadline and reads a body up to a limit.</summary>
    private readonly PluginHttp _http;

    /// <summary>Where the API answers and the token the requests are signed with.</summary>
    private readonly HetznerEndpoint _endpoint;

    /// <summary>Structured logger; it never receives the token, a name or the platform's text.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the sender.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the API answers and the token to sign with.</param>
    /// <param name="time">The clock the deadlines of a call are measured on.</param>
    /// <param name="logger">Structured logger.</param>
    public HetznerSender(HttpClient http, HetznerEndpoint endpoint, TimeProvider time, ILogger logger)
    {
        _client = http;
        _http = new PluginHttp(time);
        _endpoint = endpoint;
        _logger = logger;
    }

    /// <summary>Sends a call and reads the JSON it answers.</summary>
    /// <typeparam name="TWire">The shape of the answer.</typeparam>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The answer, or a clear, final refusal.</returns>
    /// <exception cref="HetznerApiException">
    /// The platform answered something that leaves the outcome unknown, or the answer is not the expected JSON.
    /// </exception>
    public async Task<HetznerResult<TWire>> SendAsync<TWire>(HetznerCall call, CancellationToken ct)
        where TWire : class
    {
        var answer = await ExchangeAsync(call, ct);
        return answer.Failure is { } failure
            ? HetznerResult<TWire>.Fail(failure)
            : HetznerResult<TWire>.Accept(Read<TWire>(call, answer.Value.Status, answer.Value.Text));
    }

    /// <summary>
    /// Sends a call whose success answers no body, such as the delete of an image, and reads nothing of the answer.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success, or a clear, final refusal.</returns>
    /// <exception cref="HetznerApiException">
    /// The platform answered something that leaves the outcome unknown.
    /// </exception>
    public async Task<HetznerResult> SendWithoutAnswerAsync(HetznerCall call, CancellationToken ct)
    {
        var answer = await ExchangeAsync(call, ct);
        return answer.Failure is { } failure ? HetznerResult.Fail(failure) : HetznerResult.Accept();
    }

    /// <summary>
    /// Sends a call and reads the status and the text of its answer, deciding every error answer from its HTTP status
    /// and its short code alone.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The status and text of a success, or a clear, final refusal.</returns>
    /// <exception cref="HetznerApiException">
    /// The platform answered something that leaves the outcome unknown.
    /// </exception>
    private async Task<HetznerResult<HetznerAnswer>> ExchangeAsync(HetznerCall call, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(call.Method, _endpoint.Resolve(call.Path, call.Query));
        message.Headers.Authorization = _endpoint.Authorization();
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        if (call.Body is { } body)
        {
            message.Content = JsonContent.Create(body, body.GetType(), null, Json);
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(_client, message, HetznerLimits.Timeout, ct);
        }
        catch (PluginHttpException exception)
        {
            throw Translate(call, null, exception);
        }

        int status;
        string text;
        bool succeeded;
        using (response)
        {
            status = (int)response.StatusCode;
            succeeded = response.IsSuccessStatusCode;
            try
            {
                // The answer is trusted only when it came from the API, also after a redirect.
                PluginHttp.EnsureFinalHost(response, _endpoint.BaseAddress);
                var bytes = await _http.ReadBoundedAsync(
                    response,
                    HetznerLimits.MaxResponseBytes,
                    HetznerLimits.Timeout,
                    ct);
                text = Encoding.UTF8.GetString(bytes);
            }
            catch (PluginHttpException exception)
            {
                throw Translate(call, status, exception);
            }
        }

        if (succeeded)
        {
            return HetznerResult<HetznerAnswer>.Accept(new HetznerAnswer(status, text));
        }

        var code = ReadErrorCode(text);
        if (HetznerErrors.Classify(status, code) is { } failure)
        {
            _logger.LogWarning("Hetzner Cloud {Operation} was refused (HTTP {Status}).", call.Operation, status);
            return HetznerResult<HetznerAnswer>.Fail(failure);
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
    /// Turns a fault of the HTTP helper into the plugin's own exception. This is the one place the faults are mapped.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="status">The HTTP status, or <see langword="null"/> when no answer had arrived.</param>
    /// <param name="exception">The fault; it holds no address, and only its kind is logged.</param>
    /// <returns>The exception to throw.</returns>
    private HetznerApiException Translate(HetznerCall call, int? status, PluginHttpException exception)
    {
        switch (exception.Fault)
        {
            case PluginHttpFault.TooLarge:
                return Refuse(HetznerApiProblem.InvalidAnswer, call, status, "the answer is too large to read");
            case PluginHttpFault.UnexpectedHost:
                return Refuse(HetznerApiProblem.ForeignAddress, call, status, "the answer did not come from the API");
            case PluginHttpFault.TimedOut:
                _logger.LogWarning("Hetzner Cloud {Operation} timed out ({Reason}).", call.Operation, exception.Fault);
                return new HetznerApiException(
                    HetznerApiProblem.TimedOut,
                    call.Operation,
                    "the platform did not answer in time");
            case PluginHttpFault.Transport:
                _logger.LogWarning(
                    "Hetzner Cloud {Operation} could not reach the platform ({Reason}).",
                    call.Operation,
                    exception.Fault);
                return new HetznerApiException(
                    HetznerApiProblem.Unreachable,
                    call.Operation,
                    "the platform could not be reached");
            default:
                throw new InvalidOperationException("Unknown HTTP fault.");
        }
    }

    /// <summary>
    /// Builds the exception for a fault that concerns an answer, naming its HTTP status when there is one.
    /// </summary>
    /// <param name="problem">The kind of problem.</param>
    /// <param name="call">The call.</param>
    /// <param name="status">The HTTP status, or <see langword="null"/>.</param>
    /// <param name="text">The short problem.</param>
    /// <returns>The exception.</returns>
    private static HetznerApiException Refuse(HetznerApiProblem problem, HetznerCall call, int? status, string text)
    {
        return status is { } code
            ? new HetznerApiException(problem, call.Operation, code, text)
            : new HetznerApiException(problem, call.Operation, text);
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
