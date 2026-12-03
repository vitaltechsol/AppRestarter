using System.Net;
using System.Net.Sockets;
using System.Text;
using AppRestarter.Models;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>
/// The app-port listener end to end: real sockets, with the real senders
/// (RoutineExecutor / PcPowerController / AppStatusManager) talking to it.
/// </summary>
public class RemoteCommandServerTests : IDisposable
{
    private readonly TestProcessHost _host = new();
    private readonly Control _control = TestControl.Create();
    private readonly List<ApplicationDetails> _localApps = new();
    private readonly List<string> _log = new();
    private readonly List<(ApplicationDetails app, bool start, bool stop)> _calls = new();
    private readonly List<ApplicationDetails> _pcCommands = new();
    private readonly AppStatusManager _status;
    private readonly RemoteCommandServer _server;

    public RemoteCommandServerTests()
    {
        _status = new AppStatusManager(_control, _ => { }, () => true, () => _localApps, () => 1, () => 8000);
        var handler = new RemoteCommandHandler(_log.Add)
        {
            ControlApp = (a, s, t) => { lock (_calls) _calls.Add((a, s, t)); return Task.CompletedTask; },
            RestartPc = a => { lock (_pcCommands) _pcCommands.Add(a); },
            ShutdownPc = a => { lock (_pcCommands) _pcCommands.Add(a); },
            HandleStatusBatch = _status.HandleAppStatusBatchReceived,
        };
        _server = new RemoteCommandServer(handler, _log.Add, () => 2000);
        _server.Start(0, IPAddress.Loopback);
    }

    public void Dispose()
    {
        _server.Dispose();
        _status.Dispose();
        _control.Dispose();
        _host.Dispose();
    }

    private async Task<string> SendRaw(byte[] payload, bool readReply = false)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, _server.Port);
        var stream = client.GetStream();
        await stream.WriteAsync(payload);
        client.Client.Shutdown(SocketShutdown.Send);

        if (!readReply) return "";
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private bool WaitForCalls(int n) => TestProcessHost.WaitUntil(() => { lock (_calls) return _calls.Count >= n; });

    // ---------- Receiving ----------

    [Fact]
    public async Task ControlRequest_ReachesTheControlCallback()
    {
        await SendRaw(RemoteCommandHandlerTests.Bytes(new ApplicationDetails { Name = "A", StartRequested = true }));

        Assert.True(WaitForCalls(1));
        Assert.True(_calls[0].start);
    }

    [Fact]
    public async Task StatusBatchRequest_GetsAReplyOnTheSameConnection()
    {
        var running = _host.CreateApp();
        using var _ = _host.StartDirect();
        _localApps.Add(running);
        var req = new AppStatusBatchRequest
        {
            ActionType = RemoteActionType.AppStatusBatch,
            Apps = new() { new ApplicationDetails { RestartPath = running.RestartPath, ProcessName = running.ProcessName } },
        };

        var reply = await SendRaw(RemoteCommandHandlerTests.Bytes(req), readReply: true);

        var lines = reply.Split('\n');
        Assert.Equal("STATUSBATCH", lines[0]);
        Assert.EndsWith("|Running|green", lines[1]);
    }

    [Fact]
    public async Task ServerKeepsServing_AfterGarbageEmptyAndNilPayloads()
    {
        await SendRaw(Encoding.UTF8.GetBytes("not xml at all"));
        await SendRaw(Array.Empty<byte>());
        await SendRaw(Encoding.UTF8.GetBytes(
            "<ApplicationDetails xmlns=\"http://schemas.datacontract.org/2004/07/AppRestarter\" " +
            "xmlns:i=\"http://www.w3.org/2001/XMLSchema-instance\" i:nil=\"true\" />"));

        await SendRaw(RemoteCommandHandlerTests.Bytes(new ApplicationDetails { Name = "after", StopRequested = true }));

        Assert.True(WaitForCalls(1)); // the nil message used to end the listener thread for good
        Assert.Equal("after", _calls[0].app.Name);
    }

    [Fact]
    public async Task ServerKeepsServing_WhenAClientConnectsAndDropsWithoutSendingAnything()
    {
        using (var rude = new TcpClient())
        {
            await rude.ConnectAsync(IPAddress.Loopback, _server.Port);
        }

        await SendRaw(RemoteCommandHandlerTests.Bytes(new ApplicationDetails { Name = "ok", StartRequested = true }));

        Assert.True(WaitForCalls(1));
    }

    [Fact]
    public async Task ManyClientsInARow_AreAllHandled()
    {
        for (int i = 0; i < 20; i++)
            await SendRaw(RemoteCommandHandlerTests.Bytes(new ApplicationDetails { Name = "n" + i, StartRequested = true }));

        Assert.True(WaitForCalls(20));
        Assert.Equal(20, _calls.Select(c => c.app.Name).Distinct().Count());
    }

    [Fact]
    public async Task Stop_ClosesThePort_AndStartCanRebind()
    {
        int port = _server.Port;

        _server.Stop();
        await Assert.ThrowsAnyAsync<SocketException>(async () =>
        {
            using var c = new TcpClient();
            await c.ConnectAsync(IPAddress.Loopback, port);
        });

        _server.Start(port, IPAddress.Loopback);
        await SendRaw(RemoteCommandHandlerTests.Bytes(new ApplicationDetails { StartRequested = true }));
        Assert.True(WaitForCalls(1));
    }

    [Fact]
    public void Start_OnAPortInUse_Throws()
    {
        using var other = new RemoteCommandServer(new RemoteCommandHandler());

        Assert.ThrowsAny<SocketException>(() => other.Start(_server.Port, IPAddress.Loopback));
    }

    // ---------- Real senders -> this receiver ----------

    [Fact]
    public async Task RoutineExecutor_RemoteRestartStep_ArrivesAsStartAndStop()
    {
        var remote = new ApplicationDetails { Name = "Arena", ProcessName = "arena", RestartPath = @"C:\Arena.exe", ClientIP = "127.0.0.1" };
        var exec = new RoutineExecutor(new() { remote }, _log.Add, appPort: _server.Port);
        var routine = new Routine
        {
            Steps = { new RoutineStep { Action = new RoutineAction { Type = ActionType.Restart, TargetId = remote.Id } } },
        };

        await exec.ExecuteRoutineAsync(routine);

        Assert.True(WaitForCalls(1));
        var call = _calls[0];
        Assert.True(call.start && call.stop);
        Assert.Equal("Arena", call.app.Name); // reaches the receiver now that Name is a DataMember
        Assert.Equal(@"C:\Arena.exe", call.app.RestartPath);
        Assert.Null(call.app.ClientIP);
    }

    [Fact]
    public async Task PcPowerController_Restart_ArrivesAsPcRestart()
    {
        var pc = new PcInfo { Name = "Stage", IP = "127.0.0.1" };

        await PcPowerController.RestartAsync(pc, _server.Port, _log.Add);

        Assert.True(TestProcessHost.WaitUntil(() => { lock (_pcCommands) return _pcCommands.Count == 1; }));
        Assert.Equal("127.0.0.1", _pcCommands[0].ClientIP);
        Assert.Equal("Stage", _pcCommands[0].Name);
    }

    [Fact]
    public async Task RemoteWaitForApp_UsesRealStatusReply()
    {
        // RoutineExecutor.IsRemoteAppRunningAsync (sender) against AppStatusManager (receiver).
        var app = _host.CreateApp();
        _localApps.Add(app);
        var asSeenByCaller = new ApplicationDetails
        {
            Name = app.Name, ProcessName = app.ProcessName, RestartPath = app.RestartPath, ClientIP = "127.0.0.1",
        };
        var exec = new RoutineExecutor(new() { asSeenByCaller }, _log.Add, appPort: _server.Port);
        var wait = new WaitCondition { Type = WaitType.AppRunning, AppId = asSeenByCaller.Id, AppStartTimeoutSeconds = 5 };
        var routine = new Routine { Steps = { new RoutineStep { WaitConditions = { wait } } } };

        _ = Task.Run(async () => { await Task.Delay(800); AppLauncher.Start(app)?.Dispose(); });

        await exec.ExecuteRoutineAsync(routine); // completes once the "remote" app is actually running

        Assert.True(ProcessTerminator.IsRunning(app));
    }
}
