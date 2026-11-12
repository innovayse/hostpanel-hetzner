using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application;

/// <summary>
/// What every operation on an existing server shares: reading the server the host's reference names, turning a failure
/// into an outcome and a refusal reason, refusing in the one way the plugin refuses for access, and refusing to act on
/// a server that is in the middle of another change.
/// </summary>
internal static class HetznerServerAccess
{
    /// <summary>The problem reported when a missing resource turns up where the plugin expected it to exist.</summary>
    private const string UnexpectedNotFound = "a resource the plugin expected to exist is missing";

    /// <summary>Reads the server a service refers to.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service; its reference is the platform's id of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The server, or <c>NotFound</c> when the reference is not one the plugin issued or the project holds no such
    /// server.
    /// </returns>
    public static Task<HetznerResult<HetznerServer>> LoadAsync(
        IHetznerApi api,
        PanelService service,
        CancellationToken ct)
    {
        return HetznerReferences.TryParse(service.ProvisioningRef, out var id)
            ? api.GetServerAsync(id, ct)
            : Task.FromResult(HetznerResult<HetznerServer>.Fail(HetznerFailure.NotFound));
    }

    /// <summary>Turns a failure into the reason the host shows.</summary>
    /// <param name="failure">The failure.</param>
    /// <returns>The refusal reason.</returns>
    /// <exception cref="HetznerApiException">
    /// <paramref name="failure"/> is <see cref="HetznerFailure.NotFound"/>: a missing resource is an outcome of its own
    /// where it is expected, and anywhere else it is an answer the plugin cannot act on.
    /// </exception>
    public static PanelRefusalReason ToRefusal(HetznerFailure failure)
    {
        return failure switch
        {
            HetznerFailure.AccessDenied => PanelRefusalReason.AccessDenied,
            HetznerFailure.LimitReached => PanelRefusalReason.LimitReached,
            HetznerFailure.NameTaken => PanelRefusalReason.NameInvalid,
            HetznerFailure.Protected => PanelRefusalReason.Other,
            // NotFound has no reason of its own, and a value outside the enum is no failure the plugin knows, so
            // both are an answer the plugin cannot act on.
            _ => throw new HetznerApiException(HetznerApiProblem.Unexpected, UnexpectedNotFound),
        };
    }

    /// <summary>Turns a failure into the answer of an operation that returns no value.</summary>
    /// <param name="failure">The failure.</param>
    /// <returns><c>NotFound</c> for a missing server, otherwise a refusal.</returns>
    public static PanelActionResult ActionFor(HetznerFailure failure)
    {
        if (failure == HetznerFailure.NotFound)
        {
            return PanelActionResult.NotFound();
        }

        return PanelActionResult.Refused(ToRefusal(failure));
    }

    /// <summary>Turns the result of a call that returns no value into the answer of an operation.</summary>
    /// <param name="result">The result of the call.</param>
    /// <param name="onSuccess">The answer when the call succeeded.</param>
    /// <returns><paramref name="onSuccess"/>, or the answer for the failure.</returns>
    public static PanelActionResult ActionFor(HetznerResult result, PanelActionResult onSuccess)
    {
        return result.Failure is { } failure ? ActionFor(failure) : onSuccess;
    }

    /// <summary>Turns a failure into the answer of an operation that returns a value.</summary>
    /// <typeparam name="T">The kind of value.</typeparam>
    /// <param name="failure">The failure.</param>
    /// <returns><c>NotFound</c> for a missing server, otherwise a refusal.</returns>
    public static ValueResult<T, PanelRefusalReason> ValueFor<T>(HetznerFailure failure)
        where T : class
    {
        return failure == HetznerFailure.NotFound
            ? ValueResult<T, PanelRefusalReason>.NotFound()
            : ValueResult<T, PanelRefusalReason>.Refused(ToRefusal(failure));
    }

    /// <summary>
    /// Builds the refusal of an operation that returns no value for a caller that may not do it: a saved server that
    /// cannot be called, or a server the host has suspended.
    /// </summary>
    /// <returns>A refusal with <see cref="PanelRefusalReason.AccessDenied"/>.</returns>
    public static PanelActionResult AccessDenied()
    {
        return PanelActionResult.Refused(ToRefusal(HetznerFailure.AccessDenied));
    }

    /// <summary>
    /// Builds the refusal of an operation that returns a value for a caller that may not do it: a saved server that
    /// cannot be called, or a server the host has suspended.
    /// </summary>
    /// <typeparam name="T">The kind of value the operation answers.</typeparam>
    /// <returns>A refusal with <see cref="PanelRefusalReason.AccessDenied"/>.</returns>
    public static ValueResult<T, PanelRefusalReason> AccessDenied<T>()
        where T : class
    {
        return ValueResult<T, PanelRefusalReason>.Refused(ToRefusal(HetznerFailure.AccessDenied));
    }

    /// <summary>Makes sure a server is running or off, the two states an operation can act on.</summary>
    /// <param name="server">The server.</param>
    /// <exception cref="HetznerApiException">
    /// The server is being created, started, stopped, moved, rebuilt or deleted, or its status is unknown. The host
    /// retries the operation when the platform has finished.
    /// </exception>
    public static void RequireSettled(HetznerServer server)
    {
        if (server.Status is not (HetznerServerStatus.Running or HetznerServerStatus.Off))
        {
            throw new HetznerApiException(
                HetznerApiProblem.ServerBusy,
                "the server is changing state or its state is unknown");
        }
    }
}
