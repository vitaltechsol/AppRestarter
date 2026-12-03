using System.Text;
using AppRestarter.Models;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>
/// Routine execution, local vs remote. Remote PCs are simulated by a loopback FakeAppServer;
/// the executor is given its port explicitly.
/// </summary>
public class RoutineExecutorTests : IDisposable
{
    private readonly TestProcessHost _host = new();
    private readonly List<FakeAppServer> _servers = new();
    private readonly List<string> _log = new();

    public void Dispose()
    {
        foreach (var s in _servers) s.Dispose();
        _host.Dispose();
    }

    private FakeAppServer NewServer(Func<byte[], byte[]?>? reply = null)
    {
        var s = new FakeAppServer(reply);
        _servers.Add(s);
        return s;
    }

    private RoutineExecutor NewExecutor(
        List<ApplicationDetails> apps, int port = 2024, List<PcInfo>? pcs = null, List<RemoteAppReference>? refs = null)
        => new(apps, _log.Add, pcs, refs, port);

    private static Routine OneStep(ActionType type, string targetId, TargetType target = TargetType.App,
        params WaitCondition[] waits)
        => new()
        {
            Name = "r",
            Steps =
            {
                new RoutineStep
                {
                    Action = new RoutineAction { Type = type, TargetId = targetId, TargetType = target },
                    WaitConditions = waits.ToList(),
                }
            }
        };

    private ApplicationDetails RemoteApp(FakeAppServer? _ = null) => new()
    {
        Name = "RemoteApp",
        ProcessName = "remoteproc",
        RestartPath = @"C:\remote\app.exe",
        ClientIP = "127.0.0.1",
        StartMinimized = true,
    };

    // ---------- Local ----------

    [Fact]
    public async Task Local_StartStep_StartsProcess()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, app.Id));

        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public async Task Local_StopStep_StopsProcess()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();
        var exec = NewExecutor(new() { app });

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Stop, app.Id));

        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public async Task Local_RestartStep_ReplacesProcess()
    {
        var app = _host.CreateApp();
        using var original = _host.StartDirect();
        var exec = NewExecutor(new() { app });

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Restart, app.Id));

        Assert.True(original.WaitForExit(5000));
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public async Task Local_MultiStepRoutine_RunsInOrder()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });
        var routine = new Routine
        {
            Steps =
            {
                new RoutineStep { Action = new RoutineAction { Type = ActionType.Start, TargetId = app.Id } },
                new RoutineStep
                {
                    WaitConditions = { new WaitCondition { Type = WaitType.AppRunning, AppId = app.Id, AppStartTimeoutSeconds = 10 } },
                    Action = new RoutineAction { Type = ActionType.Stop, TargetId = app.Id },
                },
            }
        };

        await exec.ExecuteRoutineAsync(routine);

        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public async Task Wait_TimeDelay_Waits()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });
        var wait = new WaitCondition { Type = WaitType.TimeDelay, WaitTimeSeconds = 1 };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, app.Id, TargetType.App, wait));

        Assert.True(sw.ElapsedMilliseconds >= 900);
    }

    [Fact]
    public async Task Wait_AppRunning_CompletesOnceAppAppears()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = app.Id, AppStartTimeoutSeconds = 10 };

        _ = Task.Run(async () => { await Task.Delay(500); AppLauncher.Start(app)?.Dispose(); });

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Minimize, app.Id, TargetType.App, wait));

        Assert.True(ProcessTerminator.IsRunning(app));
    }

    [Fact]
    public async Task Wait_AppRunning_TimesOut()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = app.Id, AppStartTimeoutSeconds = 1 };

        await Assert.ThrowsAsync<TimeoutException>(() =>
            exec.ExecuteRoutineAsync(OneStep(ActionType.Start, app.Id, TargetType.App, wait)));

        Assert.False(ProcessTerminator.IsRunning(app)); // the action after the failed wait never ran
    }

    [Fact]
    public async Task Cancellation_StopsRoutineBeforeNextStep()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            exec.ExecuteRoutineAsync(OneStep(ActionType.Start, app.Id), cts.Token));

        Assert.False(ProcessTerminator.IsRunning(app));
    }

    [Fact]
    public async Task Cancellation_DuringTimeDelay_Aborts()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });
        using var cts = new CancellationTokenSource(200);
        var wait = new WaitCondition { Type = WaitType.TimeDelay, WaitTimeSeconds = 30 };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            exec.ExecuteRoutineAsync(OneStep(ActionType.Start, app.Id, TargetType.App, wait), cts.Token));
    }

    [Fact]
    public async Task UnknownAppTarget_IsSkippedSilently()
    {
        var exec = NewExecutor(new());

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, "no-such-app")); // must not throw
    }

    [Fact]
    public async Task PcAndGroupTargets_AreNotImplementedYet_AndDoNothing()
    {
        // Documents current behaviour (TODO in RoutineExecutor): PC/Group steps are silently ignored.
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, app.Name, TargetType.PC));
        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, "grp", TargetType.Group));

        Assert.False(ProcessTerminator.IsRunning(app));
    }

    [Fact]
    public async Task RunScript_ExecutesScriptAndWaitsForIt()
    {
        var marker = Path.Combine(_host.Directory, "marker.txt");
        var script = Path.Combine(_host.Directory, "run.cmd");
        File.WriteAllText(script, $"@echo done> \"{marker}\"\r\n");
        var exec = NewExecutor(new());
        var routine = new Routine
        {
            Steps = { new RoutineStep { Action = new RoutineAction { Type = ActionType.RunScript, ScriptPath = script } } }
        };

        await exec.ExecuteRoutineAsync(routine);

        Assert.True(File.Exists(marker)); // executor waited for the script to finish
    }

    [Fact]
    public async Task RunScript_MissingFile_LogsAndContinues()
    {
        var exec = NewExecutor(new());
        var routine = new Routine
        {
            Steps = { new RoutineStep { Action = new RoutineAction { Type = ActionType.RunScript, ScriptPath = @"C:\nope\missing.cmd" } } }
        };

        await exec.ExecuteRoutineAsync(routine);

        Assert.Contains(_log, l => l.Contains("file not found"));
    }

    // ---------- Remote ----------

    [Fact]
    public async Task Remote_StartStep_SendsStartToRemotePc_AndStartsNothingLocally()
    {
        using var server = NewServer();
        var local = _host.CreateApp();
        var remote = RemoteApp();
        remote.RestartPath = local.RestartPath; // would start the local exe if (wrongly) run locally
        remote.ProcessName = local.ProcessName;
        var exec = NewExecutor(new() { remote }, server.Port);

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, remote.Id));

        Assert.True(server.WaitForRequests(1));
        var req = FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]);
        Assert.Equal(RemoteActionType.AppControl, req.ActionType);
        Assert.True(req.StartRequested);
        Assert.False(req.StopRequested);
        Assert.Equal(remote.RestartPath, req.RestartPath);
        Assert.True(req.StartMinimized);
        Assert.False(ProcessTerminator.IsRunning(local));
    }

    [Fact]
    public async Task Remote_StopStep_SendsStopOnly()
    {
        using var server = NewServer();
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Stop, remote.Id));

        Assert.True(server.WaitForRequests(1));
        var req = FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]);
        Assert.False(req.StartRequested);
        Assert.True(req.StopRequested);
    }

    [Fact]
    public async Task Remote_RestartStep_SendsSingleStartAndStopRequest()
    {
        using var server = NewServer();
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Restart, remote.Id));

        Assert.True(server.WaitForRequests(1));
        await Task.Delay(300);
        Assert.Single(server.Requests); // remote PC does the stop/delay/start itself
        var req = FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]);
        Assert.True(req.StartRequested);
        Assert.True(req.StopRequested);
    }

    [Fact]
    public async Task Remote_ControlRequest_SkipsConfirmationOnTheRemotePc()
    {
        using var server = NewServer();
        var remote = RemoteApp();
        remote.NoWarn = false;
        var exec = NewExecutor(new() { remote }, server.Port);

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, remote.Id));

        Assert.True(server.WaitForRequests(1));
        Assert.True(FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]).NoWarn);
    }

    [Fact]
    public async Task Remote_ReferenceStep_ResolvesToPcIp()
    {
        using var server = NewServer();
        var pc = new PcInfo { Id = "pc-1", Name = "Stage", IP = "127.0.0.1" };
        var r = new RemoteAppReference
        {
            PcId = pc.Id, CachedName = "Resolume", CachedProcessName = "Arena", CachedRestartPath = @"C:\Arena.exe",
        };
        var exec = NewExecutor(new(), server.Port, new() { pc }, new() { r });

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, r.Id));

        Assert.True(server.WaitForRequests(1));
        var req = FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]);
        Assert.Equal("Arena", req.ProcessName);
        Assert.Equal(@"C:\Arena.exe", req.RestartPath);
        Assert.Equal("127.0.0.1", req.ClientIP);
    }

    [Fact]
    public async Task Remote_ReferenceToUnknownPc_IsSkipped()
    {
        using var server = NewServer();
        var r = new RemoteAppReference { PcId = "deleted-pc", CachedName = "Resolume" };
        var exec = NewExecutor(new(), server.Port, new(), new() { r });

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Start, r.Id));

        await Task.Delay(300);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Remote_PcOffline_LogsErrorAndRoutineContinues()
    {
        int closedPort;
        using (var probe = new FakeAppServer()) closedPort = probe.Port;
        var remote = RemoteApp();
        var local = _host.CreateApp();
        var exec = NewExecutor(new() { remote, local }, closedPort);
        var routine = new Routine
        {
            Steps =
            {
                new RoutineStep { Action = new RoutineAction { Type = ActionType.Start, TargetId = remote.Id } },
                new RoutineStep { Action = new RoutineAction { Type = ActionType.Start, TargetId = local.Id } },
            }
        };

        await exec.ExecuteRoutineAsync(routine);

        Assert.Contains(_log, l => l.StartsWith("Error sending remote app control request"));
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(local)));
    }

    [Fact]
    public async Task Remote_KeyboardShortcutStep_SendsRoutineActionRequest()
    {
        using var server = NewServer();
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);
        var routine = new Routine
        {
            Steps = { new RoutineStep { Action = new RoutineAction { Type = ActionType.KeyboardShortcut, TargetId = remote.Id, Keys = "^s" } } }
        };

        await exec.ExecuteRoutineAsync(routine);

        Assert.True(server.WaitForRequests(1));
        var req = FakeAppServer.Deserialize<RemoteRoutineActionRequest>(server.Requests[0]);
        Assert.Equal("KeyboardShortcut", req.RoutineActionType);
        Assert.Equal("^s", req.Keys);
        Assert.Equal(RemoteActionType.RoutineAction, req.ActionType);
    }

    [Fact]
    public async Task Remote_ClickStep_SendsCoordinates()
    {
        using var server = NewServer();
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);
        var routine = new Routine
        {
            Steps = { new RoutineStep { Action = new RoutineAction { Type = ActionType.ClickArea, TargetId = remote.Id, ClickX = 120, ClickY = 45 } } }
        };

        await exec.ExecuteRoutineAsync(routine);

        Assert.True(server.WaitForRequests(1));
        var req = FakeAppServer.Deserialize<RemoteRoutineActionRequest>(server.Requests[0]);
        Assert.Equal("ClickArea", req.RoutineActionType);
        Assert.Equal(120, req.ClickX);
        Assert.Equal(45, req.ClickY);
    }

    [Fact]
    public async Task Remote_MinimizeStep_SendsMinimize()
    {
        using var server = NewServer();
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Minimize, remote.Id));

        Assert.True(server.WaitForRequests(1));
        Assert.Equal("Minimize", FakeAppServer.Deserialize<RemoteRoutineActionRequest>(server.Requests[0]).RoutineActionType);
    }

    private static byte[] StatusReply(string running, string color = "green")
        => Encoding.UTF8.GetBytes($"STATUSBATCH\nRemoteApp|remoteproc|C:\\remote\\app.exe|{running}|{color}");

    [Fact]
    public async Task Remote_WaitAppRunning_CompletesWhenRemoteReportsRunning()
    {
        using var server = NewServer(_ => StatusReply("Running"));
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = remote.Id, AppStartTimeoutSeconds = 5 };

        await exec.ExecuteRoutineAsync(OneStep(ActionType.Minimize, remote.Id, TargetType.App, wait));

        // 1st request = status poll, 2nd = the Minimize action itself
        Assert.True(server.WaitForRequests(2));
        Assert.Equal(RemoteActionType.AppStatusBatch, FakeAppServer.Deserialize<AppStatusBatchRequest>(server.Requests[0]).ActionType);
    }

    [Fact]
    public async Task Remote_WaitAppRunning_TimesOutWhenRemoteReportsStopped()
    {
        using var server = NewServer(_ => StatusReply("Stopped", "gray"));
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = remote.Id, AppStartTimeoutSeconds = 1 };

        await Assert.ThrowsAsync<TimeoutException>(() =>
            exec.ExecuteRoutineAsync(OneStep(ActionType.Minimize, remote.Id, TargetType.App, wait)));
    }

    [Fact]
    public async Task Remote_WaitAppRunning_InvalidReplyCountsAsNotRunning()
    {
        using var server = NewServer(_ => Encoding.UTF8.GetBytes("garbage"));
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = remote.Id, AppStartTimeoutSeconds = 1 };

        await Assert.ThrowsAsync<TimeoutException>(() =>
            exec.ExecuteRoutineAsync(OneStep(ActionType.Minimize, remote.Id, TargetType.App, wait)));
    }

    // ---------- Suspected bugs ----------

    [Fact]
    public async Task Wait_AppRunning_ForUnresolvableApp_ShouldNotSilentlyPass()
    {
        var app = _host.CreateApp();
        var exec = NewExecutor(new() { app });
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = "deleted", AppStartTimeoutSeconds = 1 };

        await Assert.ThrowsAnyAsync<Exception>(() =>
            exec.ExecuteRoutineAsync(OneStep(ActionType.Start, app.Id, TargetType.App, wait)));
    }

    [Fact]
    public async Task Remote_WaitAppRunning_ShouldMatchPathExactly()
    {
        using var server = NewServer(_ => Encoding.UTF8.GetBytes("STATUSBATCH\nother|remoteproc|C:\\other\\path.exe|Running|green"));
        var remote = RemoteApp();
        var exec = NewExecutor(new() { remote }, server.Port);
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = remote.Id, AppStartTimeoutSeconds = 1 };

        await Assert.ThrowsAsync<TimeoutException>(() =>
            exec.ExecuteRoutineAsync(OneStep(ActionType.Minimize, remote.Id, TargetType.App, wait)));
    }
}
