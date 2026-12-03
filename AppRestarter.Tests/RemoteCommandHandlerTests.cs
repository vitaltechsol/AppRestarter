using System.Runtime.Serialization;
using System.Text;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>Payload decoding and routing of the app-port protocol (no sockets).</summary>
public class RemoteCommandHandlerTests
{
    private readonly List<string> _log = new();
    private readonly List<(ApplicationDetails app, bool start, bool stop)> _control = new();
    private readonly List<ApplicationDetails> _restarts = new();
    private readonly List<ApplicationDetails> _shutdowns = new();
    private readonly List<RemoteRoutineActionRequest> _routineActions = new();
    private readonly List<AppStatusBatchRequest> _batches = new();
    private readonly RemoteCommandHandler _handler;

    public RemoteCommandHandlerTests()
    {
        _handler = new RemoteCommandHandler(_log.Add)
        {
            ControlApp = (a, s, t) => { _control.Add((a, s, t)); return Task.CompletedTask; },
            RestartPc = _restarts.Add,
            ShutdownPc = _shutdowns.Add,
            RunRoutineAction = _routineActions.Add,
            HandleStatusBatch = (stream, req) => { _batches.Add(req); stream.Write(Encoding.UTF8.GetBytes("STATUSBATCH\n")); },
        };
    }

    public static byte[] Bytes<T>(T value)
    {
        using var ms = new MemoryStream();
        new DataContractSerializer(typeof(T)).WriteObject(ms, value);
        return ms.ToArray();
    }

    private RemoteCommandResult Handle(byte[] payload, Stream? reply = null)
        => _handler.Handle(payload, reply ?? new MemoryStream());

    // ---------- App control ----------

    [Fact]
    public void AppControl_StartAndStop_CallsControlWithFlags_AndClearsClientIp()
    {
        var msg = new ApplicationDetails { Name = "A", ClientIP = "10.0.0.5", StartRequested = true, StopRequested = true };

        var result = Handle(Bytes(msg));

        Assert.Equal(RemoteCommandResult.AppControl, result);
        var call = Assert.Single(_control);
        Assert.True(call.start);
        Assert.True(call.stop);
        Assert.Null(call.app.ClientIP); // otherwise the control handler would forward it again (loop)
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AppControl_SingleAction_PassesExactFlags(bool start, bool stop)
    {
        Handle(Bytes(new ApplicationDetails { StartRequested = start, StopRequested = stop }));

        var call = Assert.Single(_control);
        Assert.Equal((start, stop), (call.start, call.stop));
    }

    [Fact]
    public void AppControl_WithoutStartOrStop_IsOnlyAStatusProbe()
    {
        var result = Handle(Bytes(new ApplicationDetails { StartRequested = false, StopRequested = false }));

        Assert.Equal(RemoteCommandResult.StatusProbe, result);
        Assert.Empty(_control);
    }

    [Fact]
    public void AppControl_CarriesAppIdentityToTheControlCallback()
    {
        Handle(Bytes(new ApplicationDetails
        {
            Name = "Arena", ProcessName = "arena", RestartPath = @"C:\Arena.exe", StartMinimized = true,
            StartRequested = true, StopRequested = false,
        }));

        var app = _control.Single().app;
        Assert.Equal("Arena", app.Name);
        Assert.Equal("arena", app.ProcessName);
        Assert.Equal(@"C:\Arena.exe", app.RestartPath);
        Assert.True(app.StartMinimized);
    }

    // ---------- PC power ----------

    [Fact]
    public void PcRestart_And_PcShutdown_AreRouted()
    {
        Assert.Equal(RemoteCommandResult.PcRestart,
            Handle(Bytes(new ApplicationDetails { ActionType = RemoteActionType.PcRestart, ClientIP = "10.0.0.2" })));
        Assert.Equal(RemoteCommandResult.PcShutdown,
            Handle(Bytes(new ApplicationDetails { ActionType = RemoteActionType.PcShutdown, ClientIP = "10.0.0.2" })));

        Assert.Equal("10.0.0.2", Assert.Single(_restarts).ClientIP);
        Assert.Equal("10.0.0.2", Assert.Single(_shutdowns).ClientIP);
        Assert.Empty(_control);
    }

    // ---------- Status batch ----------

    [Fact]
    public void StatusBatch_IsRoutedWithTheReplyStream()
    {
        var reply = new MemoryStream();
        var req = new AppStatusBatchRequest
        {
            ActionType = RemoteActionType.AppStatusBatch,
            Apps = new() { new ApplicationDetails { RestartPath = @"C:\a.exe" }, new ApplicationDetails { RestartPath = @"C:\b.exe" } },
        };

        var result = Handle(Bytes(req), reply);

        Assert.Equal(RemoteCommandResult.StatusBatch, result);
        Assert.Equal(2, Assert.Single(_batches).Apps.Count);
        Assert.Equal("STATUSBATCH\n", Encoding.UTF8.GetString(reply.ToArray()));
    }

    [Fact]
    public void StatusBatch_InsideApplicationDetails_AlternateProtocol_IsRouted()
    {
        var msg = new ApplicationDetails
        {
            ActionType = RemoteActionType.AppStatusBatch,
            StatusBatchApps = new() { new ApplicationDetails { RestartPath = @"C:\a.exe" } },
        };

        Assert.Equal(RemoteCommandResult.StatusBatch, Handle(Bytes(msg)));
        Assert.Single(_batches);
    }

    [Fact]
    public void StatusBatch_InsideApplicationDetails_WithoutApps_IsIgnored()
    {
        Assert.Equal(RemoteCommandResult.Ignored,
            Handle(Bytes(new ApplicationDetails { ActionType = RemoteActionType.AppStatusBatch })));
        Assert.Empty(_batches);
    }

    // ---------- Routine actions ----------

    [Fact]
    public void RoutineAction_IsRoutedWithItsDetails()
    {
        var req = new RemoteRoutineActionRequest { AppName = "Arena", RoutineActionType = "ClickArea", ClickX = 10, ClickY = 20 };

        var result = Handle(Bytes(req));

        Assert.Equal(RemoteCommandResult.RoutineAction, result);
        var got = Assert.Single(_routineActions);
        Assert.Equal("ClickArea", got.RoutineActionType);
        Assert.Equal((10, 20), (got.ClickX, got.ClickY));
        Assert.Empty(_control);
    }

    // ---------- Bad input ----------

    [Fact]
    public void EmptyPayload_IsReported()
    {
        Assert.Equal(RemoteCommandResult.EmptyPayload, Handle(Array.Empty<byte>()));
        Assert.Contains(_log, l => l.Contains("empty payload"));
    }

    [Theory]
    [InlineData("hello world")]
    [InlineData("<unclosed")]
    [InlineData("<SomethingElse xmlns=\"x\" />")]
    public void Garbage_IsUnrecognized_AndLogged_AndCallsNothing(string text)
    {
        var result = Handle(Encoding.UTF8.GetBytes(text));

        Assert.Equal(RemoteCommandResult.Unrecognized, result);
        Assert.Contains(_log, l => l.StartsWith("Serialization error"));
        Assert.Empty(_control);
        Assert.Empty(_restarts);
    }

    [Fact]
    public void NilMessage_IsIgnored()
    {
        // A nil root deserializes to null. This used to make the listener thread return and stop for good.
        var nil = "<ApplicationDetails xmlns=\"http://schemas.datacontract.org/2004/07/AppRestarter\" " +
                  "xmlns:i=\"http://www.w3.org/2001/XMLSchema-instance\" i:nil=\"true\" />";

        Assert.Equal(RemoteCommandResult.Ignored, Handle(Encoding.UTF8.GetBytes(nil)));
    }

    [Fact]
    public void LongRawPayload_IsTruncatedInTheLog()
    {
        Handle(Encoding.UTF8.GetBytes(new string('x', 5000)));

        var raw = _log.Single(l => l.StartsWith("Raw payload"));
        Assert.True(raw.Length < 1100);
        Assert.EndsWith("...", raw);
    }

    [Fact]
    public void Verbose_LogsMessages_OnlyWhenEnabled()
    {
        Handle(Bytes(new ApplicationDetails { Name = "Quiet", StartRequested = true }));
        Assert.DoesNotContain(_log, l => l.Contains("Received TCP"));

        _handler.IsVerbose = () => true;
        Handle(Bytes(new ApplicationDetails { Name = "Loud", StartRequested = true }));
        Assert.Contains(_log, l => l.Contains("Received TCP Message") && l.Contains("Loud"));
    }

    // ---------- Helpers: PC power app selection ----------

    [Fact]
    public void SelectAppsForPcPower_TakesLocalAndMatchingIp_NeverAppRestarterItself()
    {
        var local = new ApplicationDetails { Name = "Local" };
        var mine = new ApplicationDetails { Name = "Mine", ClientIP = "10.0.0.2" };
        var other = new ApplicationDetails { Name = "Other", ClientIP = "10.0.0.9" };
        var self = new ApplicationDetails { Name = "AppRestarter" };
        var selfByProc = new ApplicationDetails { Name = "Tray", ProcessName = "AppRestarter.exe" };

        var picked = RemoteCommandHandler.SelectAppsForPcPower(new[] { local, mine, other, self, selfByProc }, "10.0.0.2");

        Assert.Equal(new[] { local, mine }, picked);
    }

    [Theory]
    [InlineData("AppRestarter", null, true)]
    [InlineData("my apprestarter copy", null, true)]
    [InlineData("Tray", "apprestarter", true)]
    [InlineData("Notepad", "notepad", false)]
    [InlineData(null, null, false)]
    public void IsAppRestarterSelf(string? name, string? proc, bool expected)
    {
        Assert.Equal(expected, RemoteCommandHandler.IsAppRestarterSelf(new ApplicationDetails { Name = name!, ProcessName = proc! }));
    }

    // ---------- Helpers: routine action target ----------

    [Fact]
    public void ResolveRoutineActionApp_PrefersName_ThenProcess_ThenPath()
    {
        var byName = new ApplicationDetails { Name = "Arena", ProcessName = "p1", RestartPath = @"C:\1.exe" };
        var byProc = new ApplicationDetails { Name = "Other", ProcessName = "arena-proc", RestartPath = @"C:\2.exe" };
        var byPath = new ApplicationDetails { Name = "Third", ProcessName = "p3", RestartPath = @"C:\Arena.exe" };
        var apps = new[] { byProc, byPath, byName };

        Assert.Same(byName, RemoteCommandHandler.ResolveRoutineActionApp(
            new RemoteRoutineActionRequest { AppName = "arena" }, apps, out var f1)); Assert.True(f1);
        Assert.Same(byProc, RemoteCommandHandler.ResolveRoutineActionApp(
            new RemoteRoutineActionRequest { AppName = "zzz", ProcessName = "ARENA-PROC" }, apps, out _));
        Assert.Same(byPath, RemoteCommandHandler.ResolveRoutineActionApp(
            new RemoteRoutineActionRequest { ProcessName = "zzz", RestartPath = @"c:\arena.exe" }, apps, out _));
    }

    [Fact]
    public void ResolveRoutineActionApp_UnknownApp_IsBuiltFromTheRequest()
    {
        var app = RemoteCommandHandler.ResolveRoutineActionApp(
            new RemoteRoutineActionRequest { AppName = "Ghost", ProcessName = "ghost", RestartPath = @"C:\g.exe", StartMinimized = true },
            Array.Empty<ApplicationDetails>(), out var found);

        Assert.False(found);
        Assert.Equal("Ghost", app.Name);
        Assert.Equal(@"C:\g.exe", app.RestartPath);
        Assert.True(app.StartMinimized);
        Assert.True(string.IsNullOrWhiteSpace(app.ClientIP));
    }

    [Fact]
    public void ResolveRoutineActionApp_NoNameAtAll_UsesProcessNameOrFallbackLabel()
    {
        Assert.Equal("ghost", RemoteCommandHandler.ResolveRoutineActionApp(
            new RemoteRoutineActionRequest { ProcessName = "ghost" }, Array.Empty<ApplicationDetails>(), out _).Name);
        Assert.Equal("RemoteRoutineApp", RemoteCommandHandler.ResolveRoutineActionApp(
            new RemoteRoutineActionRequest(), Array.Empty<ApplicationDetails>(), out _).Name);
    }

    [Fact]
    public void ResolveRoutineActionApp_IgnoresRemoteMirrors_SoTheActionStaysOnThisPc()
    {
        // A mirror of the SAME app living on another PC must not capture the request:
        // acting on it would forward the action to that PC instead of running it here.
        var mirror = new ApplicationDetails { Name = "Arena", ProcessName = "arena", RestartPath = @"C:\Arena.exe", ClientIP = "10.0.0.9" };
        var request = new RemoteRoutineActionRequest { AppName = "Arena", ProcessName = "arena", RestartPath = @"C:\Arena.exe" };

        var app = RemoteCommandHandler.ResolveRoutineActionApp(request, new[] { mirror }, out var found);

        Assert.False(found);
        Assert.NotSame(mirror, app);
        Assert.True(string.IsNullOrWhiteSpace(app.ClientIP));
    }
}
