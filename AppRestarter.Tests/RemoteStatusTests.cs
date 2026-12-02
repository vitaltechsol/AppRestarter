using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>
/// The PC that RECEIVES a status-batch request (server side of the remote protocol) and how
/// local and remote apps are keyed apart.
/// </summary>
public class RemoteStatusTests : IDisposable
{
    private readonly TestProcessHost _host = new();
    private readonly Control _control = TestControl.Create();
    private readonly List<ApplicationDetails> _localApps = new();
    private readonly AppStatusManager _manager;

    public RemoteStatusTests()
    {
        _manager = new AppStatusManager(_control, _ => { }, () => true, () => _localApps, () => 1, () => 8000);
    }

    public void Dispose()
    {
        _manager.Dispose();
        _control.Dispose();
        _host.Dispose();
    }

    /// <summary>Plays the remote PC: receives the request on a real socket and answers via the handler.</summary>
    private string Serve(AppStatusBatchRequest request)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var serverTask = Task.Run(() =>
            {
                using var serverClient = listener.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                _manager.HandleAppStatusBatchReceived(stream, request);
            });

            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, port);
            using var s = client.GetStream();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            serverTask.Wait(5000);
            return Encoding.UTF8.GetString(ms.ToArray());
        }
        finally { listener.Stop(); }
    }

    private static AppStatusBatchRequest Request(params ApplicationDetails[] apps)
        => new() { ActionType = RemoteActionType.AppStatusBatch, Apps = apps.ToList() };

    [Fact]
    public void Server_ReportsRunningAndStoppedPerApp()
    {
        var running = _host.CreateApp();
        using var _ = _host.StartDirect();
        var stopped = new ApplicationDetails { Name = "Idle", ProcessName = "aprtest_idle_" + Guid.NewGuid().ToString("N")[..6], RestartPath = @"C:\idle\idle.exe" };
        _localApps.AddRange(new[] { running, stopped });

        var reply = Serve(Request(running, stopped));

        var lines = reply.Split('\n');
        Assert.Equal("STATUSBATCH", lines[0]);
        Assert.Equal($"{running.Name}|{running.ProcessName}|{running.RestartPath}|Running|green", lines[1]);
        Assert.Equal($"Idle|{stopped.ProcessName}|{stopped.RestartPath}|Stopped|gray", lines[2]);
    }

    [Fact]
    public void Server_UsesLocalConfig_ForAutoStartOrange()
    {
        // The requester doesn't know the delay; the receiving PC's own config decides "orange".
        var configured = _host.CreateApp();
        configured.AutoStart = true;
        configured.AutoStartDelayInSeconds = 30;
        _localApps.Add(configured);
        var asRequested = new ApplicationDetails { RestartPath = configured.RestartPath, ProcessName = configured.ProcessName };

        var reply = Serve(Request(asRequested));

        Assert.EndsWith("|Stopped|orange", reply.Split('\n')[1]);
    }

    [Fact]
    public void Server_AppNotInLocalConfig_FallsBackToRequestedApp()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();

        var reply = Serve(Request(app)); // _localApps is empty

        Assert.EndsWith("|Running|green", reply.Split('\n')[1]);
    }

    [Fact]
    public void Server_NullStreamOrApps_DoesNothing()
    {
        _manager.HandleAppStatusBatchReceived(null!, Request());
        _manager.HandleAppStatusBatchReceived(null!, null!);
    }

    [Fact]
    public void Server_RoutesLocalAndRemoteCopiesOfSameApp_ToDifferentKeys()
    {
        // Same exe on this PC and on a remote PC must not share state (green/red tracking).
        var local = _host.CreateApp();
        var remote = _host.CreateApp();
        remote.ClientIP = "127.0.0.1";
        using var _ = _host.StartDirect();

        _manager.MarkStopInitiatedByUs(remote); // only the remote one is "stopped by us"
        var localSnapshot = _manager.BuildWebStatusSnapshot(new[] { local });

        Assert.Single(localSnapshot);
        Assert.Equal("green", localSnapshot[0].Color);
        Assert.NotEqual(
            _manager.BuildWebStatusSnapshot(new[] { local })[0].Key,
            $"{remote.ClientIP}|PATH|{remote.RestartPath}");
    }

    // ---- Suspected bug ----

    [Fact]
    public void Server_DoesNotMutateLocalConfig_WhenMatchingARemoteMirror()
    {
        var mirror = new ApplicationDetails { Name = "Arena", ProcessName = "Arena", RestartPath = @"C:\Arena.exe", ClientIP = "10.0.0.7" };
        _localApps.Add(mirror);

        Serve(Request(new ApplicationDetails { Name = "Arena", ProcessName = "Arena", RestartPath = @"C:\Arena.exe" }));

        Assert.Equal("10.0.0.7", mirror.ClientIP);
    }
}
