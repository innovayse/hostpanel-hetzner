namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>One call to the API, described before it is sent.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Operation">
/// The label of the call, one of <c>HetznerOperations</c>, used in log lines and exception messages.
/// </param>
/// <param name="Path">The path below the version segment.</param>
/// <param name="Query">The query arguments in clear text.</param>
/// <param name="Body">The object sent as the JSON body, or <see langword="null"/> for none.</param>
internal sealed record HetznerCall(
    HttpMethod Method,
    string Operation,
    string Path,
    IReadOnlyList<KeyValuePair<string, string>> Query,
    object? Body)
{
    /// <summary>Describes a read.</summary>
    /// <param name="operation">The label of the call.</param>
    /// <param name="path">The path below the version segment.</param>
    /// <param name="query">The query arguments.</param>
    /// <returns>The call.</returns>
    public static HetznerCall Get(string operation, string path, IReadOnlyList<KeyValuePair<string, string>> query)
    {
        return new HetznerCall(HttpMethod.Get, operation, path, query, null);
    }

    /// <summary>Describes a call that starts something.</summary>
    /// <param name="operation">The label of the call.</param>
    /// <param name="path">The path below the version segment.</param>
    /// <param name="body">The JSON body, or <see langword="null"/> for none.</param>
    /// <returns>The call.</returns>
    public static HetznerCall Post(string operation, string path, object? body)
    {
        return new HetznerCall(HttpMethod.Post, operation, path, [], body);
    }

    /// <summary>Describes a call that replaces something.</summary>
    /// <param name="operation">The label of the call.</param>
    /// <param name="path">The path below the version segment.</param>
    /// <param name="body">The JSON body.</param>
    /// <returns>The call.</returns>
    public static HetznerCall Put(string operation, string path, object body)
    {
        return new HetznerCall(HttpMethod.Put, operation, path, [], body);
    }

    /// <summary>Describes a call that deletes something.</summary>
    /// <param name="operation">The label of the call.</param>
    /// <param name="path">The path below the version segment.</param>
    /// <returns>The call.</returns>
    public static HetznerCall Delete(string operation, string path)
    {
        return new HetznerCall(HttpMethod.Delete, operation, path, [], null);
    }
}
