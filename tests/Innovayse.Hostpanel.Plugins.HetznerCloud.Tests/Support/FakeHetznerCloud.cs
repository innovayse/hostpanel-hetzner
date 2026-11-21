using System.Net;
using System.Text;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

/// <summary>
/// A small Hetzner Cloud API written from its documentation: servers, server types, images and actions, kept in memory,
/// with the token check and the error shapes the plugin depends on. It records every request. A test can force any
/// answer through <see cref="Override"/>. A change takes effect at once and answers an action that needs
/// <see cref="ActionPolls"/> reads before it reports success.
/// </summary>
internal sealed class FakeHetznerCloud : HttpMessageHandler
{
    /// <summary>The project token the fake accepts; synthetic.</summary>
    public const string Token = "tok-SAMPLE-0123456789abcdefghij";

    /// <summary>The root password the fake generates; synthetic.</summary>
    public const string GeneratedPassword = "Generated-pass-7731";

    /// <summary>The VNC password the fake issues for a console; synthetic.</summary>
    public const string ConsolePassword = "vnc-secret-4412";

    /// <summary>The WebSocket address the fake issues for a console; synthetic.</summary>
    public const string ConsoleAddress = "wss://console.example.test/ws/abc123";

    /// <summary>The page size the API uses when a request names none.</summary>
    private const int DefaultPageSize = 25;

    /// <summary>The path prefix of the API.</summary>
    private const string Prefix = "/v1/";

    /// <summary>The actions by id: how many reads they still need before they report success.</summary>
    private readonly Dictionary<long, int> _pendingReads = [];

    /// <summary>The id the next server gets.</summary>
    private long _nextServerId = 1000;

    /// <summary>The id the next action gets.</summary>
    private long _nextActionId = 5000;

    /// <summary>The id the next snapshot gets.</summary>
    private long _nextSnapshotId = 7000;

    /// <summary>Gets the servers by id.</summary>
    public Dictionary<long, FakeServer> Servers { get; } = [];

    /// <summary>Gets the snapshot images by id.</summary>
    public Dictionary<long, FakeSnapshot> Snapshots { get; } = [];

    /// <summary>Gets every request, in order.</summary>
    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>
    /// Gets or sets how many reads an action needs before it reports success; zero reports it at once.
    /// </summary>
    public int ActionPolls { get; set; } = 1;

    /// <summary>
    /// Gets or sets the error code every action ends with; <see langword="null"/> lets actions succeed.
    /// </summary>
    public string? ActionError { get; set; }

    /// <summary>
    /// Gets or sets a function that may answer a request in place of the fake, or return <see langword="null"/> to let
    /// it through.
    /// </summary>
    public Func<RecordedRequest, HttpResponseMessage?>? Override { get; set; }

    /// <summary>
    /// Gets the processor samples the fake reports, as the text the platform writes; empty means a series without
    /// samples.
    /// </summary>
    public List<string> CpuSamples { get; } = ["12.5", "30.256"];

    /// <summary>Gets or sets the token the fake accepts.</summary>
    public string AcceptedToken { get; set; } = Token;

    /// <summary>Adds a server.</summary>
    /// <param name="name">The server name.</param>
    /// <param name="status">The status word.</param>
    /// <param name="serviceId">The service label, or <see langword="null"/> for none.</param>
    /// <param name="typeName">The server type name.</param>
    /// <returns>The server.</returns>
    public FakeServer AddServer(string name, string status = "running", int? serviceId = 42, string typeName = "cx22")
    {
        var server = new FakeServer
        {
            Id = _nextServerId++,
            Name = name,
            Status = status,
            TypeName = typeName,
            DiskGigabytes = DiskOf(typeName),
        };
        if (serviceId is { } id)
        {
            server.Labels["hostpanel-service"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        Servers[server.Id] = server;
        return server;
    }

    /// <summary>Adds a snapshot image of a service.</summary>
    /// <param name="description">The description, which is the name the host chose.</param>
    /// <param name="serviceId">The service label, or <see langword="null"/> for none.</param>
    /// <param name="status">The status word.</param>
    /// <returns>The snapshot.</returns>
    public FakeSnapshot AddSnapshot(string description, int? serviceId = 42, string status = "available")
    {
        var snapshot = new FakeSnapshot { Id = _nextSnapshotId++, Description = description, Status = status };
        if (serviceId is { } id)
        {
            snapshot.Labels["hostpanel-service"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        Snapshots[snapshot.Id] = snapshot;
        return snapshot;
    }

    /// <summary>Finds a server by name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The server, or <see langword="null"/>.</returns>
    public FakeServer? Find(string name)
    {
        return Servers.Values.FirstOrDefault(server => server.Name == name);
    }

    /// <summary>Counts the requests with a method and a path.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path below the version segment.</param>
    /// <returns>How many were sent.</returns>
    public int Count(HttpMethod method, string path)
    {
        return Requests.Count(request => request.Method == method && request.Path == Prefix + path);
    }

    /// <summary>Answers a request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var recorded = new RecordedRequest(
            request.Method,
            uri.Scheme,
            uri.Host,
            uri.Port,
            uri.AbsolutePath,
            uri.Query,
            ParseQuery(uri.Query),
            body,
            request.Headers.Authorization?.ToString() ?? string.Empty);
        Requests.Add(recorded);

        var answer = Override?.Invoke(recorded) ?? Authorize(recorded);

        // The real handler sets it to the request the answer finally came from, after any redirect; a test that
        // simulates a redirect sets its own.
        answer.RequestMessage ??= request;
        return answer;
    }

    /// <summary>Checks the token and answers the request by its method and path.</summary>
    /// <param name="recorded">The request, already recorded.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Authorize(RecordedRequest recorded)
    {
        return recorded.Authorization != "Bearer " + AcceptedToken
            ? Error(HttpStatusCode.Unauthorized, "unauthorized")
            : Route(recorded);
    }

    /// <summary>Builds an error answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">The error code.</param>
    /// <param name="message">The message; a test puts caller text in it to prove the plugin never reads it.</param>
    /// <returns>The answer.</returns>
    public static HttpResponseMessage Error(HttpStatusCode status, string code, string message = "synthetic message")
    {
        var error = new Dictionary<string, object?> { ["code"] = code, ["message"] = message };
        return Json(status, new Dictionary<string, object?> { ["error"] = error });
    }

    /// <summary>Builds a JSON answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="value">The body.</param>
    /// <returns>The answer.</returns>
    public static HttpResponseMessage Json(HttpStatusCode status, object value)
    {
        var content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");
        return new HttpResponseMessage(status) { Content = content };
    }

    /// <summary>Reads a query string.</summary>
    /// <param name="query">The query, with its leading question mark.</param>
    /// <returns>The arguments, decoded.</returns>
    private static Dictionary<string, string> ParseQuery(string query)
    {
        return query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(
                parts => Uri.UnescapeDataString(parts[0]),
                parts => parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty);
    }

    /// <summary>Gives the disk size of a server type.</summary>
    /// <param name="typeName">The server type name.</param>
    /// <returns>The size in gigabytes.</returns>
    private static int DiskOf(string typeName)
    {
        return typeName switch
        {
            "cx32" => 80,
            "cx42" => 160,
            _ => 40,
        };
    }

    /// <summary>Tells the locations a server type is offered in.</summary>
    /// <param name="name">The server type name.</param>
    /// <returns>The location names: the large type is offered in one location only, the rest in two.</returns>
    private static string[] LocationsOf(string name)
    {
        return name == "cx42" ? ["hel1"] : ["fsn1", "nbg1"];
    }

    /// <summary>Answers a metrics request with the processor samples the test set.</summary>
    /// <param name="server">The server.</param>
    /// <param name="request">The request, which names the kind of metric and the window.</param>
    /// <returns>The answer, or an invalid input answer for a kind or a window the fake does not take.</returns>
    private HttpResponseMessage ReadMetrics(FakeServer server, RecordedRequest request)
    {
        var valid = request.Query.GetValueOrDefault("type") == "cpu"
            && request.Query.ContainsKey("start")
            && request.Query.ContainsKey("end");
        if (!valid)
        {
            return Error(HttpStatusCode.UnprocessableEntity, "invalid_input");
        }

        var values = CpuSamples
            .Select((sample, index) => new object[] { 1_700_000_000 + (index * 60), sample })
            .ToList();
        var series = new Dictionary<string, object?>
        {
            ["cpu"] = new Dictionary<string, object?> { ["values"] = values },
        };
        return Json(
            HttpStatusCode.OK,
            new Dictionary<string, object?>
            {
                ["metrics"] = new Dictionary<string, object?> { ["time_series"] = series },
            });
    }

    /// <summary>Describes a server type.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The description as the API gives it.</returns>
    private static Dictionary<string, object?> TypeJson(string name)
    {
        var (cores, memory) = name switch
        {
            "cx32" => (4, 8),
            "cx42" => (8, 16),
            _ => (2, 4),
        };
        return new Dictionary<string, object?>
        {
            ["name"] = name,
            ["cores"] = cores,
            ["memory"] = memory,
            ["disk"] = DiskOf(name),
            ["deprecation"] = null,
            ["prices"] = LocationsOf(name)
                .Select(location => new Dictionary<string, object?> { ["location"] = location })
                .ToList(),
        };
    }

    /// <summary>Describes a server.</summary>
    /// <param name="server">The server.</param>
    /// <param name="status">The status to report.</param>
    /// <returns>The description as the API gives it.</returns>
    private static Dictionary<string, object?> ServerJson(FakeServer server, string? status = null)
    {
        return new Dictionary<string, object?>
        {
            ["id"] = server.Id,
            ["name"] = server.Name,
            ["status"] = status ?? server.Status,
            ["labels"] = server.Labels,
            ["server_type"] = TypeJson(server.TypeName),
            ["public_net"] = new Dictionary<string, object?>
            {
                ["ipv4"] = new Dictionary<string, object?> { ["ip"] = "192.0.2." + (server.Id % 200) },
                ["ipv6"] = new Dictionary<string, object?> { ["ip"] = "2001:db8:" + server.Id + "::/64" },
            },
            ["primary_disk_size"] = server.DiskGigabytes,
            ["outgoing_traffic"] = 1_000_000L,
            ["included_traffic"] = 21_990_232_555_520L,
            ["backup_window"] = server.BackupsEnabled ? "22-02" : null,
        };
    }

    /// <summary>Starts an action and describes it.</summary>
    /// <returns>The description as the API gives it.</returns>
    private Dictionary<string, object?> NewAction()
    {
        var id = _nextActionId++;
        _pendingReads[id] = ActionPolls;
        return ActionJson(id);
    }

    /// <summary>Describes an action in its current state.</summary>
    /// <param name="id">The action id.</param>
    /// <returns>The description as the API gives it.</returns>
    private Dictionary<string, object?> ActionJson(long id)
    {
        var running = _pendingReads[id] > 0;
        var failed = !running && ActionError is not null;
        return new Dictionary<string, object?>
        {
            ["id"] = id,
            ["status"] = running ? "running" : failed ? "error" : "success",
            ["error"] = failed ? ErrorJson(ActionError) : null,
        };
    }

    /// <summary>Reads a number from the query.</summary>
    /// <param name="query">The request's arguments.</param>
    /// <param name="name">The argument name.</param>
    /// <param name="fallback">The value when the request names none.</param>
    /// <returns>The number.</returns>
    private static int QueryNumber(IReadOnlyDictionary<string, string> query, string name, int fallback)
    {
        return query.TryGetValue(name, out var text)
            ? int.Parse(text, System.Globalization.CultureInfo.InvariantCulture)
            : fallback;
    }

    /// <summary>
    /// Keeps the items whose name equals the name filter of the request, or every item when it has none.
    /// </summary>
    /// <param name="all">Every item.</param>
    /// <param name="request">The request.</param>
    /// <returns>The items.</returns>
    private static List<Dictionary<string, object?>> ByName(
        List<Dictionary<string, object?>> all,
        RecordedRequest request)
    {
        if (!request.Query.TryGetValue("name", out var name))
        {
            return all;
        }

        return all.Where(item => (string?)item["name"] == name).ToList();
    }

    /// <summary>Describes an error as the API gives it inside a failed action.</summary>
    /// <param name="code">The error code.</param>
    /// <returns>The description.</returns>
    private static Dictionary<string, object?> ErrorJson(string? code)
    {
        return new Dictionary<string, object?> { ["code"] = code, ["message"] = "synthetic" };
    }

    /// <summary>Builds a list answer.</summary>
    /// <param name="key">The name of the list member.</param>
    /// <param name="all">Every item.</param>
    /// <param name="query">The request's arguments.</param>
    /// <returns>The answer, holding the requested page.</returns>
    private static HttpResponseMessage Page(
        string key,
        List<Dictionary<string, object?>> all,
        IReadOnlyDictionary<string, string> query)
    {
        var page = QueryNumber(query, "page", 1);
        var size = QueryNumber(query, "per_page", DefaultPageSize);
        var items = all.Skip((page - 1) * size).Take(size).ToList();
        var last = page * size >= all.Count;
        return Json(
            HttpStatusCode.OK,
            new Dictionary<string, object?>
            {
                [key] = items,
                ["meta"] = new Dictionary<string, object?>
                {
                    ["pagination"] = new Dictionary<string, object?>
                    {
                        ["page"] = page,
                        ["next_page"] = last ? null : page + 1,
                        ["total_entries"] = all.Count,
                    },
                },
            });
    }

    /// <summary>Answers a request by its method and path.</summary>
    /// <param name="request">The request, already recorded and authorized.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Route(RecordedRequest request)
    {
        var path = request.Path[Prefix.Length..].Split('/');
        return (request.Method.Method, path) switch
        {
            ("GET", ["servers"]) => ListServers(request),
            ("POST", ["servers"]) => CreateServer(request),
            ("GET", ["servers", var id]) => WithServer(
                id,
                server => Json(HttpStatusCode.OK, new Dictionary<string, object?> { ["server"] = ServerJson(server) })),
            ("GET", ["servers", var id, "metrics"]) => WithServer(id, server => ReadMetrics(server, request)),
            ("DELETE", ["servers", var id]) => WithServer(id, DeleteServer),
            ("POST", ["servers", var id, "actions", var action]) => WithServer(
                id, server => RunAction(server, action, request)),
            ("GET", ["actions", var id]) => ReadAction(id),
            ("GET", ["server_types"]) => ListTypes(request),
            ("GET", ["images"]) => ListImages(request),
            ("DELETE", ["images", var id]) => DeleteImage(id),
            _ => Error(HttpStatusCode.NotFound, "not_found"),
        };
    }

    /// <summary>Runs a function on the server an id names, or answers not found.</summary>
    /// <param name="id">The id as text.</param>
    /// <param name="run">The function.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage WithServer(string id, Func<FakeServer, HttpResponseMessage> run)
    {
        return long.TryParse(id, out var number) && Servers.TryGetValue(number, out var server)
            ? run(server)
            : Error(HttpStatusCode.NotFound, "not_found");
    }

    /// <summary>Lists servers, filtered by name when asked.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage ListServers(RecordedRequest request)
    {
        var all = Servers.Values
            .OrderBy(server => server.Id)
            .Where(server => !request.Query.TryGetValue("name", out var name) || server.Name == name)
            .Select(server => ServerJson(server))
            .ToList();
        return Page("servers", all, request.Query);
    }

    /// <summary>Lists the server types; one is deprecated and never listed as orderable.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage ListTypes(RecordedRequest request)
    {
        var all = new List<Dictionary<string, object?>> { TypeJson("cx22"), TypeJson("cx32"), TypeJson("cx42") };
        var old = TypeJson("cx11");
        old["deprecation"] = new Dictionary<string, object?> { ["announced"] = "2026-01-01T00:00:00+00:00" };
        all.Add(old);
        return Page("server_types", ByName(all, request), request.Query);
    }

    /// <summary>
    /// Lists the system images; one is deprecated and one is listed twice, as an image for each processor architecture
    /// is.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage ListImages(RecordedRequest request)
    {
        if (request.Query.GetValueOrDefault("type") == "snapshot")
        {
            return ListSnapshots(request);
        }

        var all = new List<Dictionary<string, object?>>
        {
            Image("ubuntu-24.04", "Ubuntu 24.04", null),
            Image("ubuntu-24.04", "Ubuntu 24.04", null),
            Image("debian-12", "Debian 12", null),
            Image("ubuntu-18.04", "Ubuntu 18.04", "2023-06-01T00:00:00+00:00"),
        };
        return Page("images", ByName(all, request), request.Query);
    }

    /// <summary>Lists the snapshot images, narrowed by the label selector of the request when it has one.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage ListSnapshots(RecordedRequest request)
    {
        var selector = request.Query.GetValueOrDefault("label_selector")?.Split('=', 2);
        var all = Snapshots.Values
            .OrderBy(snapshot => snapshot.Id)
            .Where(snapshot => selector is not { Length: 2 }
                || (snapshot.Labels.TryGetValue(selector[0], out var value) && value == selector[1]))
            .Select(SnapshotJson)
            .ToList();
        return Page("images", all, request.Query);
    }

    /// <summary>Deletes a snapshot image; the answer has no body, as the platform's has none.</summary>
    /// <param name="id">The id as text.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage DeleteImage(string id)
    {
        if (!long.TryParse(id, out var number) || !Snapshots.TryGetValue(number, out var snapshot))
        {
            return Error(HttpStatusCode.NotFound, "not_found");
        }

        if (snapshot.DeleteProtected)
        {
            return Error(HttpStatusCode.Forbidden, "protected");
        }

        Snapshots.Remove(number);
        return new HttpResponseMessage(HttpStatusCode.NoContent);
    }

    /// <summary>Describes a snapshot image.</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>The description as the API gives it.</returns>
    private static Dictionary<string, object?> SnapshotJson(FakeSnapshot snapshot)
    {
        return new Dictionary<string, object?>
        {
            ["id"] = snapshot.Id,
            ["type"] = "snapshot",
            ["status"] = snapshot.Status,
            ["name"] = null,
            ["description"] = snapshot.Description,
            ["image_size"] = snapshot.Status == "creating" ? null : snapshot.SizeGigabytes,
            ["created"] = "2026-11-10T08:00:00+00:00",
            ["labels"] = snapshot.Labels,
            ["deprecated"] = null,
        };
    }

    /// <summary>Describes an image.</summary>
    /// <param name="name">The name.</param>
    /// <param name="description">The display name.</param>
    /// <param name="deprecated">The deprecation date, or <see langword="null"/>.</param>
    /// <returns>The description as the API gives it.</returns>
    private static Dictionary<string, object?> Image(string name, string description, string? deprecated)
    {
        return new Dictionary<string, object?>
        {
            ["name"] = name,
            ["description"] = description,
            ["deprecated"] = deprecated,
            ["type"] = "system",
        };
    }

    /// <summary>Creates a server from the body of a create call.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage CreateServer(RecordedRequest request)
    {
        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        var name = root.GetProperty("name").GetString() ?? string.Empty;
        if (Find(name) is not null)
        {
            return Error(HttpStatusCode.Conflict, "uniqueness_error", "server name is already used: " + name);
        }

        var server = AddServer(name, "running", null, root.GetProperty("server_type").GetString() ?? string.Empty);
        server.Image = root.GetProperty("image").GetString();
        server.UserData = root.TryGetProperty("user_data", out var userData) ? userData.GetString() : null;
        server.Location = root.TryGetProperty("location", out var location) ? location.GetString() : null;
        server.FirewallIds = root.TryGetProperty("firewalls", out var firewalls)
            ? firewalls.EnumerateArray().Select(entry => entry.GetProperty("firewall").GetInt64()).ToList()
            : [];
        server.NetworkIds = root.TryGetProperty("networks", out var networks)
            ? networks.EnumerateArray().Select(entry => entry.GetInt64()).ToList()
            : [];
        foreach (var label in root.GetProperty("labels").EnumerateObject())
        {
            server.Labels[label.Name] = label.Value.GetString() ?? string.Empty;
        }

        return Json(
            HttpStatusCode.Created,
            new Dictionary<string, object?>
            {
                ["server"] = ServerJson(server, "initializing"),
                ["action"] = NewAction(),
                ["next_actions"] = new List<Dictionary<string, object?>> { NewAction() },
                ["root_password"] = GeneratedPassword,
            });
    }

    /// <summary>Deletes a server.</summary>
    /// <param name="server">The server.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage DeleteServer(FakeServer server)
    {
        if (server.Locked)
        {
            return Error(HttpStatusCode.Locked, "locked");
        }

        if (server.DeleteProtected)
        {
            return Error(HttpStatusCode.Forbidden, "protected");
        }

        Servers.Remove(server.Id);
        return Json(HttpStatusCode.OK, new Dictionary<string, object?> { ["action"] = NewAction() });
    }

    /// <summary>Runs one action on a server.</summary>
    /// <param name="server">The server.</param>
    /// <param name="action">The action name.</param>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage RunAction(FakeServer server, string action, RecordedRequest request)
    {
        if (server.Locked)
        {
            return Error(HttpStatusCode.Locked, "locked");
        }

        var reply = new Dictionary<string, object?> { ["action"] = NewAction() };
        switch (action)
        {
            case "poweron":
            case "reboot":
                server.Status = "running";
                break;
            case "poweroff":
                server.Status = "off";
                break;
            case "rebuild":
                using (var rebuild = JsonDocument.Parse(request.Body))
                {
                    server.Image = rebuild.RootElement.GetProperty("image").GetString();
                }

                reply["root_password"] = GeneratedPassword;
                break;
            case "reset_password":
                reply["root_password"] = GeneratedPassword;
                break;
            case "change_type":
                if (server.Status != "off")
                {
                    return Error(HttpStatusCode.UnprocessableEntity, "invalid_input");
                }

                using (var change = JsonDocument.Parse(request.Body))
                {
                    server.TypeName = change.RootElement.GetProperty("server_type").GetString() ?? server.TypeName;
                }

                server.DiskGigabytes = Math.Max(server.DiskGigabytes, DiskOf(server.TypeName));
                break;
            case "create_image":
                using (var image = JsonDocument.Parse(request.Body))
                {
                    var made = AddSnapshot(
                        image.RootElement.GetProperty("description").GetString() ?? string.Empty,
                        null,
                        "creating");
                    foreach (var label in image.RootElement.GetProperty("labels").EnumerateObject())
                    {
                        made.Labels[label.Name] = label.Value.GetString() ?? string.Empty;
                    }

                    reply["image"] = SnapshotJson(made);
                }

                break;
            case "enable_backup":
                server.BackupsEnabled = true;
                break;
            case "request_console":
                reply["wss_url"] = ConsoleAddress;
                reply["password"] = ConsolePassword;
                break;
            default:
                return Error(HttpStatusCode.NotFound, "not_found");
        }

        return Json(HttpStatusCode.Created, reply);
    }

    /// <summary>Reads an action, moving it one step towards its end.</summary>
    /// <param name="id">The id as text.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage ReadAction(string id)
    {
        if (!long.TryParse(id, out var number) || !_pendingReads.ContainsKey(number))
        {
            return Error(HttpStatusCode.NotFound, "not_found");
        }

        _pendingReads[number] = Math.Max(0, _pendingReads[number] - 1);
        return Json(HttpStatusCode.OK, new Dictionary<string, object?> { ["action"] = ActionJson(number) });
    }
}
