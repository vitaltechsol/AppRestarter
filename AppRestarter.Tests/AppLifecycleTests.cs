using System.Runtime.Serialization;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>
/// Core flow: add an app -> start -> stop -> restart, against a real (throw-away) process.
/// </summary>
public class AppLifecycleTests : IDisposable
{
    private readonly TestProcessHost _host = new();

    public void Dispose() => _host.Dispose();

    // ---- Add app ----

    [Fact]
    public void NewApp_HasSensibleDefaults()
    {
        var app = new ApplicationDetails { Name = "x" };

        Assert.False(string.IsNullOrWhiteSpace(app.Id));
        Assert.True(app.Enabled);
        Assert.Equal(RemoteActionType.AppControl, app.ActionType);
        Assert.False(app.AutoStart);
        Assert.Empty(app.GroupNames);
    }

    [Fact]
    public void NewApps_GetUniqueIds()
    {
        Assert.NotEqual(new ApplicationDetails().Id, new ApplicationDetails().Id);
    }

    [Fact]
    public void App_SurvivesRemoteSerializationRoundTrip()
    {
        var app = _host.CreateApp();
        app.StartMinimized = true;
        app.NoWarn = true;

        var serializer = new DataContractSerializer(typeof(ApplicationDetails));
        using var ms = new MemoryStream();
        serializer.WriteObject(ms, app);
        ms.Position = 0;
        var copy = (ApplicationDetails)serializer.ReadObject(ms)!;

        Assert.Equal(app.Id, copy.Id);
        Assert.Equal(app.ProcessName, copy.ProcessName);
        Assert.Equal(app.RestartPath, copy.RestartPath);
        Assert.True(copy.StartMinimized);
        Assert.True(copy.NoWarn);
    }

    [Fact]
    public void NotStartedApp_IsReportedStopped()
    {
        var app = _host.CreateApp();

        Assert.False(ProcessTerminator.IsRunning(app));
    }

    // ---- Start ----

    [Fact]
    public void Start_LaunchesProcess_AndIsRunningDetectsIt()
    {
        var app = _host.CreateApp();

        using var p = AppLauncher.Start(app);

        Assert.NotNull(p);
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public void Start_WithoutRestartPath_DoesNothing()
    {
        var app = new ApplicationDetails { Name = "nopath", ProcessName = _host.ProcessName };

        Assert.Null(AppLauncher.Start(app));
        Assert.Null(AppLauncher.Start(null!));
    }

    // ---- Stop ----

    [Fact]
    public async Task Stop_TerminatesRunningProcess()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();
        Assert.True(ProcessTerminator.IsRunning(app));

        int stopped = await ProcessTerminator.StopAsync(app, null!, timeoutMs: 2000);

        Assert.Equal(1, stopped);
        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public async Task Stop_WhenNotRunning_ReturnsZero()
    {
        var app = _host.CreateApp();

        Assert.Equal(0, await ProcessTerminator.StopAsync(app, null!, timeoutMs: 500));
    }

    [Fact]
    public async Task Stop_WithNullApp_ReturnsZero()
    {
        Assert.Equal(0, await ProcessTerminator.StopAsync(null!, null!));
    }

    [Fact]
    public async Task Stop_ByProcessNameAndPath_OnlyMatchesThatPath()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();

        // Same process name, but a different (non-matching) path: must not kill ours.
        var other = new ApplicationDetails
        {
            Name = "other",
            ProcessName = _host.ProcessName,
            RestartPath = Path.Combine(Path.GetTempPath(), "somewhere_else", _host.ProcessName + ".exe"),
        };

        Assert.Equal(0, await ProcessTerminator.StopAsync(other, null!, timeoutMs: 500));
        Assert.True(ProcessTerminator.IsRunning(app));
    }

    [Fact]
    public async Task Stop_ByPathOnly_WorksWithoutProcessName()
    {
        var app = new ApplicationDetails { Name = "pathonly", RestartPath = _host.ExePath };
        using var _ = _host.StartDirect();
        Assert.True(ProcessTerminator.IsRunning(app));

        Assert.Equal(1, await ProcessTerminator.StopAsync(app, null!, timeoutMs: 2000));
        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));
    }

    // ---- Restart ----

    [Fact]
    public async Task Restart_ReplacesRunningProcessWithNewOne()
    {
        var app = _host.CreateApp();
        using var original = _host.StartDirect();
        int originalPid = original.Id;

        using var restarted = await AppLauncher.RestartAsync(app, stopTimeoutMs: 2000, restartDelayMs: 100);

        Assert.NotNull(restarted);
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));
        Assert.True(original.WaitForExit(5000));
        Assert.NotEqual(originalPid, restarted!.Id);
        Assert.Equal(1, _host.RunningCount);
    }

    [Fact]
    public async Task Restart_WhenNotRunning_JustStarts()
    {
        var app = _host.CreateApp();

        using var p = await AppLauncher.RestartAsync(app, stopTimeoutMs: 500, restartDelayMs: 50);

        Assert.NotNull(p);
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));
    }

    [Fact]
    public async Task Restart_Cancelled_DoesNotStartAgain()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AppLauncher.RestartAsync(app, stopTimeoutMs: 2000, restartDelayMs: 5000, cancellationToken: cts.Token));

        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));
    }
}
