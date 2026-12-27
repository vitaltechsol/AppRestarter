using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AppRestarter.Models;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>
/// The HTTP API behind the web UI, run against a real WebServer bound to 127.0.0.1.
/// </summary>
[Collection("Network")]
public class WebServerTests : IDisposable
{
    private readonly TestProcessHost _host = new();
    private readonly List<WebServer> _servers = new();
    private readonly List<FakeAppServer> _fakePcs = new();
    private readonly List<string> _log = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly List<ApplicationDetails> _apps = new();
    private readonly List<PcInfo> _pcs = new();
    private readonly List<GroupDetails> _groups = new();
    private readonly List<Routine> _routines = new();
    private readonly List<RemoteRoutineReference> _remoteRoutines = new();
    private readonly AppSettings _settings = new(); 
    private readonly string _html;

    public WebServerTests()
    {
        _html = Path.Combine(_host.Directory, "index.html");
        File.WriteAllText(_html, "<html>hello</html>");
    }

    public void Dispose()
    {
        // bounded: a stuck listener must never hang the whole test run
        foreach (var s in _servers) Task.Run(s.Stop).Wait(5000);
        foreach (var f in _fakePcs) f.Dispose();
        _http.Dispose();
        _host.Dispose();
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private (WebServer server, string url) StartServer(
        Func<List<AppStatusManager.AppWebStatus>>? status = null,
        List<ApplicationDetails>? apps = null,
        List<Routine>? routines = null,
        List<RemoteRoutineReference>? remoteRoutines = null)
    {
        var server = new WebServer(apps ?? _apps, _pcs, _groups, routines ?? _routines, remoteRoutines ?? _remoteRoutines,
            _log.Add, _html, _settings, status);
        int port = FreePort();
        server.Start(port, "127.0.0.1");
        _servers.Add(server);
        var url = $"http://127.0.0.1:{port}";
        // wait until it answers
        Assert.True(TestProcessHost.WaitUntil(() =>
        {
            try { _http.GetAsync(url + "/groups").Result.Dispose(); return true; } catch { return false; }
        }, 5000), "web server did not start: " + string.Join("; ", _log));
        return (server, url);
    }

    private static StringContent Json(object body)
        => new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    private static ApplicationDetails App(string name, string? group = null, string? ip = null, bool enabled = true)
        => new() { Name = name, ProcessName = name.ToLower(), RestartPath = @"C:\apps\" + name + ".exe", GroupName = group, ClientIP = ip, Enabled = enabled };

    // ---------- Static content / lists ----------

    [Fact]
    public async Task Root_ServesIndexHtml()
    {
        var (_, url) = StartServer();

        var res = await _http.GetAsync(url + "/");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("<html>hello</html>", await res.Content.ReadAsStringAsync());
        Assert.StartsWith("text/html", res.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Root_WhenIndexMissing_Returns404()
    {
        File.Delete(_html);
        var (_, url) = StartServer();

        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync(url + "/")).StatusCode);
    }

    [Fact]
    public async Task UnknownRoute_And_WrongMethod_Return404()
    {
        var (_, url) = StartServer();

        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync(url + "/nope")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync(url + "/restart")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync(url + "/apps", Json(new { }))).StatusCode);
    }

    [Fact]
    public async Task Apps_ListsOnlyEnabledLocalApps_WithIds()
    {
        _apps.Add(App("Local"));
        _apps.Add(App("Disabled", enabled: false));
        _apps.Add(App("Remote", ip: "10.0.0.5"));
        var (_, url) = StartServer();

        var doc = JsonDocument.Parse(await _http.GetStringAsync(url + "/apps"));

        var only = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal("Local", only.GetProperty("Name").GetString());
        Assert.Equal(_apps[0].Id, only.GetProperty("Id").GetString());
    }

    [Fact]
    public async Task AppsAll_IncludesRemoteMirrors_ButNotDisabled()
    {
        _apps.Add(App("Local"));
        _apps.Add(App("Disabled", enabled: false));
        _apps.Add(App("Remote", ip: "10.0.0.5"));
        var (_, url) = StartServer();

        var doc = JsonDocument.Parse(await _http.GetStringAsync(url + "/apps/all"));

        var names = doc.RootElement.EnumerateArray().Select(e => e.GetProperty("Name").GetString()).ToList();
        Assert.Equal(new[] { "Local", "Remote" }, names);
        Assert.Equal("10.0.0.5", doc.RootElement[1].GetProperty("ClientIP").GetString());
    }

    [Fact]
    public async Task Groups_Pcs_Routines_RemoteRoutines_AreListed()
    {
        _groups.Add(new GroupDetails { Name = "Stage", DontWarn = true });
        _pcs.Add(new PcInfo { Name = "On", IP = "10.0.0.1" });
        _pcs.Add(new PcInfo { Name = "Off", IP = "10.0.0.2", Enabled = false });
        _routines.Add(new Routine { Name = "Open" });
        _remoteRoutines.Add(new RemoteRoutineReference { RemoteHost = "10.0.0.1", RemoteRoutineId = "x", CachedName = "Far" });
        var (_, url) = StartServer();

        var groups = JsonDocument.Parse(await _http.GetStringAsync(url + "/groups")).RootElement;
        var pcs = JsonDocument.Parse(await _http.GetStringAsync(url + "/pcs")).RootElement;
        var routines = JsonDocument.Parse(await _http.GetStringAsync(url + "/routines")).RootElement;
        var remote = JsonDocument.Parse(await _http.GetStringAsync(url + "/remote-routines")).RootElement;

        Assert.True(groups[0].GetProperty("DontWarn").GetBoolean());
        Assert.Equal("On", Assert.Single(pcs.EnumerateArray()).GetProperty("Name").GetString()); // disabled PC hidden
        Assert.Equal("Open", routines[0].GetProperty("Name").GetString());
        Assert.Equal("Far", remote[0].GetProperty("CachedName").GetString());
    }

    [Fact]
    public async Task AppStatus_ReturnsProviderSnapshot()
    {
        var (_, url) = StartServer(() => new()
        {
            new AppStatusManager.AppWebStatus { Name = "A", RunningText = "Running", Color = "green" },
        });

        var doc = JsonDocument.Parse(await _http.GetStringAsync(url + "/app-status"));

        Assert.Equal("green", doc.RootElement[0].GetProperty("Color").GetString());
    }

    [Fact]
    public async Task AppStatus_WithoutProvider_ReturnsEmptyList()
    {
        var (_, url) = StartServer();

        Assert.Equal("[]", await _http.GetStringAsync(url + "/app-status"));
    }

    // ---------- Control: by id ----------

    [Fact]
    public async Task AppsControl_StartOnly_RaisesRestartEventAndSetsFlags()
    {
        var app = App("A");
        _apps.Add(app);
        var (server, url) = StartServer();
        var raised = new List<string>();
        server.RestartRequested += (_, a) => { lock (raised) raised.Add("restart:" + a.Name); };
        server.StopRequested += (_, a) => { lock (raised) raised.Add("stop:" + a.Name); };

        var res = await _http.PostAsync(url + "/apps/control", Json(new { AppId = app.Id, Start = true, Stop = false }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(TestProcessHost.WaitUntil(() => { lock (raised) return raised.Count >= 1; }));
        Assert.Equal(new[] { "restart:A" }, raised);
        Assert.True(app.StartRequested);
        Assert.False(app.StopRequested);
    }

    [Fact]
    public async Task AppsControl_StopOnly_RaisesStopEventOnly()
    {
        var app = App("A");
        _apps.Add(app);
        var (server, url) = StartServer();
        var raised = new List<string>();
        server.RestartRequested += (_, a) => { lock (raised) raised.Add("restart"); };
        server.StopRequested += (_, a) => { lock (raised) raised.Add("stop"); };

        await _http.PostAsync(url + "/apps/control", Json(new { AppId = app.Id, Start = false, Stop = true }));

        Assert.True(TestProcessHost.WaitUntil(() => { lock (raised) return raised.Count >= 1; }));
        await Task.Delay(200);
        Assert.Equal(new[] { "stop" }, raised);
    }

    [Fact]
    public async Task AppsControl_UnknownId_Returns404_AndRaisesNothing()
    {
        _apps.Add(App("A"));
        var (server, url) = StartServer();
        int raised = 0;
        server.RestartRequested += (_, _) => Interlocked.Increment(ref raised);
        server.StopRequested += (_, _) => Interlocked.Increment(ref raised);

        var res = await _http.PostAsync(url + "/apps/control", Json(new { AppId = "nope", Start = true }));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        await Task.Delay(200);
        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task AppsControl_AcceptsLowercaseJsonKeys()
    {
        var app = App("A");
        _apps.Add(app);
        var (_, url) = StartServer();

        var res = await _http.PostAsync(url + "/apps/control",
            new StringContent($"{{\"appId\":\"{app.Id}\",\"start\":true}}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    // ---------- Control: by name ----------

    [Fact]
    public async Task Restart_ByName_RaisesRestartEvent()
    {
        _apps.Add(App("Arena"));
        var (server, url) = StartServer();
        ApplicationDetails? got = null;
        server.RestartRequested += (_, a) => got = a;

        var res = await _http.PostAsync(url + "/restart", Json(new { Name = "Arena" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("Arena", got?.Name);
    }

    [Fact]
    public async Task Stop_ByName_RaisesStopEvent()
    {
        _apps.Add(App("Arena"));
        var (server, url) = StartServer();
        ApplicationDetails? got = null;
        server.StopRequested += (_, a) => got = a;

        var res = await _http.PostAsync(url + "/stop", Json(new { Name = "Arena" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("Arena", got?.Name);
    }

    [Theory]
    [InlineData("/restart")]
    [InlineData("/stop")]
    public async Task RestartAndStop_UnknownName_Return404(string route)
    {
        var (_, url) = StartServer();

        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync(url + route, Json(new { Name = "ghost" }))).StatusCode);
    }

    [Fact]
    public async Task MalformedBody_Returns500_AndServerKeepsRunning()
    {
        var (_, url) = StartServer();

        var bad = await _http.PostAsync(url + "/restart", new StringContent("not json", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.InternalServerError, bad.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync(url + "/groups")).StatusCode);
    }

    // ---------- Groups ----------

    [Fact]
    public async Task RestartGroup_HitsEveryMemberByGroupNameOrGroupNames_CaseInsensitive()
    {
        _apps.Add(App("A", group: "show"));
        var b = App("B"); b.GroupNames.Add("SHOW"); _apps.Add(b);
        _apps.Add(App("C", group: "other"));
        var (server, url) = StartServer();
        var hit = new List<string>();
        server.RestartRequested += (_, a) => { lock (hit) hit.Add(a.Name); };

        var res = await _http.PostAsync(url + "/restart-group", Json(new { GroupName = "Show" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("2 app(s)", await res.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "A", "B" }, hit.OrderBy(x => x));
    }

    [Fact]
    public async Task StopGroup_StopsEveryMember()
    {
        _apps.Add(App("A", group: "g"));
        _apps.Add(App("B", group: "g"));
        var (server, url) = StartServer();
        int stops = 0;
        server.StopRequested += (_, _) => Interlocked.Increment(ref stops);

        var res = await _http.PostAsync(url + "/stop-group", Json(new { GroupName = "g" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(2, stops);
    }

    [Theory]
    [InlineData("/restart-group")]
    [InlineData("/stop-group")]
    public async Task GroupActions_MissingName_400_UnknownGroup_404(string route)
    {
        _apps.Add(App("A", group: "g"));
        var (_, url) = StartServer();

        Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsync(url + route, Json(new { GroupName = "" }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync(url + route, Json(new { GroupName = "none" }))).StatusCode);
    }

    // ---------- Routines ----------

    [Fact]
    public async Task RoutinesExecute_RunsRoutineOnThisPc()
    {
        var app = _host.CreateApp();
        _apps.Add(app);
        var routine = new Routine
        {
            Name = "go",
            Steps = { new RoutineStep { Action = new RoutineAction { Type = ActionType.Start, TargetId = app.Id } } },
        };
        _routines.Add(routine);
        var (_, url) = StartServer();

        var res = await _http.PostAsync(url + "/routines/execute", Json(new { Id = routine.Id }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));
        Assert.True(TestProcessHost.WaitUntil(() => _log.Any(l => l.Contains("'go' completed"))));
    }

    [Fact]
    public async Task RoutinesExecute_UnknownId_Returns404()
    {
        var (_, url) = StartServer();

        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync(url + "/routines/execute", Json(new { Id = "x" }))).StatusCode);
    }

    [Fact]
    public async Task RoutinesExecute_FailingRoutine_IsLoggedNotCrashed()
    {
        var app = _host.CreateApp();
        _apps.Add(app);
        var routine = new Routine
        {
            Name = "bad",
            Steps =
            {
                new RoutineStep
                {
                    WaitConditions = { new WaitCondition { Type = WaitType.AppRunning, AppId = app.Id, AppStartTimeoutSeconds = 1 } },
                    Action = new RoutineAction { Type = ActionType.Stop, TargetId = app.Id },
                },
            },
        };
        _routines.Add(routine);
        var (_, url) = StartServer();

        var res = await _http.PostAsync(url + "/routines/execute", Json(new { Id = routine.Id }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(TestProcessHost.WaitUntil(() => _log.Any(l => l.Contains("'bad' failed")), 8000));
    }

    [Fact]
    public async Task RemoteRoutinesExecute_ForwardsToTheOtherPcsWebServer()
    {
        // PC "far" has a routine that starts an app; PC "near" only holds a reference to it.
        var app = _host.CreateApp();
        var farApps = new List<ApplicationDetails> { app };
        var farRoutine = new Routine
        {
            Name = "far-go",
            Steps = { new RoutineStep { Action = new RoutineAction { Type = ActionType.Start, TargetId = app.Id } } },
        };
        var (_, farUrl) = StartServer(apps: farApps, routines: new List<Routine> { farRoutine });
        var farPort = new Uri(farUrl).Port;

        var reference = new RemoteRoutineReference
        {
            RemoteHost = "127.0.0.1", RemotePort = farPort, RemoteRoutineId = farRoutine.Id, CachedName = "far-go",
        };
        var (_, nearUrl) = StartServer(remoteRoutines: new List<RemoteRoutineReference> { reference });

        var res = await _http.PostAsync(nearUrl + "/remote-routines/execute", Json(new { Id = reference.Id }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public async Task RemoteRoutinesExecute_UnknownReference_Returns404()
    {
        var (_, url) = StartServer();

        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync(url + "/remote-routines/execute", Json(new { Id = "x" }))).StatusCode);
    }

    [Fact]
    public async Task RemoteRoutinesExecute_UnreachablePc_IsLogged()
    {
        var reference = new RemoteRoutineReference { RemoteHost = "127.0.0.1", RemotePort = FreePort(), RemoteRoutineId = "x", CachedName = "gone" };
        var (_, url) = StartServer(remoteRoutines: new List<RemoteRoutineReference> { reference });

        var res = await _http.PostAsync(url + "/remote-routines/execute", Json(new { Id = reference.Id }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode); // accepted; failure is reported asynchronously
        Assert.True(TestProcessHost.WaitUntil(() => _log.Any(l => l.StartsWith("Error executing remote routine 'gone'")), 8000));
    }

    // ---------- PC power ----------

    [Fact]
    public async Task PcRestart_ByName_SendsTcpCommandToThatPc()
    {
        var fake = new FakeAppServer();
        _fakePcs.Add(fake);
        _settings.AppPort = fake.Port;
        _pcs.Add(new PcInfo { Name = "Stage", IP = "127.0.0.1" });
        var (_, url) = StartServer();

        var res = await _http.PostAsync(url + "/pc/restart", Json(new { Name = "stage" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(fake.WaitForRequests(1));
        Assert.Equal(RemoteActionType.PcRestart, FakeAppServer.Deserialize<ApplicationDetails>(fake.Requests[0]).ActionType);
    }

    [Fact]
    public async Task PcShutdown_ByIp_SendsTcpCommand()
    {
        var fake = new FakeAppServer();
        _fakePcs.Add(fake);
        _settings.AppPort = fake.Port;
        _pcs.Add(new PcInfo { Name = "Stage", IP = "127.0.0.1" });
        var (_, url) = StartServer();

        var res = await _http.PostAsync(url + "/pc/shutdown", Json(new { IP = "127.0.0.1" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(fake.WaitForRequests(1));
        Assert.Equal(RemoteActionType.PcShutdown, FakeAppServer.Deserialize<ApplicationDetails>(fake.Requests[0]).ActionType);
    }

    [Theory]
    [InlineData("/pc/restart")]
    [InlineData("/pc/shutdown")]
    public async Task PcCommands_UnknownPc_Return404(string route)
    {
        var (_, url) = StartServer();

        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync(url + route, Json(new { Name = "ghost" }))).StatusCode);
    }

    // ---------- WebSocket / lifecycle ----------

    [Fact]
    public async Task WebSocket_SendsInitialStatusSnapshot()
    {
        var (_, url) = StartServer(() => new()
        {
            new AppStatusManager.AppWebStatus { Name = "A", Color = "red" },
        });
        using var ws = new ClientWebSocket();
        ws.Options.Proxy = null; // never route a loopback socket through a system/IDE proxy
        using var cts = new CancellationTokenSource(5000);

        try
        {
            await ws.ConnectAsync(new Uri(url.Replace("http://", "ws://") + "/ws"), cts.Token);
            var buf = new byte[4096];
            var result = await ws.ReceiveAsync(buf, cts.Token);

            var doc = JsonDocument.Parse(Encoding.UTF8.GetString(buf, 0, result.Count));
            Assert.Equal("red", doc.RootElement[0].GetProperty("Color").GetString());
        }
        finally
        {
            // Leave the server's receive loop cleanly and never let teardown wait on the socket.
            try
            {
                using var closeCts = new CancellationTokenSource(1000);
                await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "done", closeCts.Token);
            }
            catch { }
            ws.Abort();
        }
    }

    [Fact]
    public async Task Stop_ThenStartAgain_ServesRequests()
    {
        var (server, url) = StartServer();
        var port = new Uri(url).Port;

        server.Stop();
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => _http.GetAsync(url + "/groups"));

        server.Start(port, "127.0.0.1");
        Assert.True(TestProcessHost.WaitUntil(() =>
        {
            try { return _http.GetAsync(url + "/groups").Result.IsSuccessStatusCode; } catch { return false; }
        }, 5000));
    }

    [Fact]
    public void Constructor_RejectsNullRequiredArguments()
    {
        Assert.Throws<ArgumentNullException>(() => new WebServer(null!, _pcs, _groups, _routines, _remoteRoutines, _log.Add, _html, _settings));
        Assert.Throws<ArgumentNullException>(() => new WebServer(_apps, null!, _groups, _routines, _remoteRoutines, _log.Add, _html, _settings));
        Assert.Throws<ArgumentNullException>(() => new WebServer(_apps, _pcs, _groups, _routines, _remoteRoutines, null!, _html, _settings));
        Assert.Throws<ArgumentNullException>(() => new WebServer(_apps, _pcs, _groups, _routines, _remoteRoutines, _log.Add, _html, null!));
    }
}
