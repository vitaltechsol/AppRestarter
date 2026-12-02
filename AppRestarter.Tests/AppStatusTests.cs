using Xunit;

namespace AppRestarter.Tests;

/// <summary>
/// Status colours shown for the add -> start -> stop -> unexpected-stop flow.
/// Uses BuildStatusLine, which runs the same state logic as the UI indicators.
/// </summary>
public class AppStatusTests : IDisposable
{
    private readonly TestProcessHost _host = new();
    private readonly Control _control = TestControl.Create();
    private readonly List<ApplicationDetails> _apps = new();
    private readonly AppStatusManager _manager;

    public AppStatusTests()
    {
        _manager = new AppStatusManager(
            _control, _ => { }, () => true, () => _apps, () => 2024, () => 8000);
    }

    public void Dispose()
    {
        _manager.Dispose();
        _control.Dispose();
        _host.Dispose();
    }

    private string Color(ApplicationDetails app)
        => _manager.BuildStatusLine(app, includeHeader: false, batchFormat: true).Split('|')[4];

    [Fact]
    public void AddedButNeverStarted_IsGray()
    {
        var app = _host.CreateApp();
        _apps.Add(app);

        Assert.Equal("gray", Color(app));
    }

    [Fact]
    public void Running_IsGreen()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();

        Assert.Equal("green", Color(app));
    }

    [Fact]
    public async Task StoppedByUs_StaysGray_NotRed()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();
        Assert.Equal("green", Color(app));

        _manager.MarkStopInitiatedByUs(app);
        await ProcessTerminator.StopAsync(app, null!, timeoutMs: 2000);
        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));

        Assert.Equal("gray", Color(app));
    }

    [Fact]
    public async Task StoppedBehindOurBack_IsRed()
    {
        var app = _host.CreateApp();
        using var _ = _host.StartDirect();
        Assert.Equal("green", Color(app));

        // Killed without MarkStopInitiatedByUs => unexpected
        await ProcessTerminator.StopAsync(app, null!, timeoutMs: 2000);
        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));

        Assert.Equal("red", Color(app));
    }

    [Fact]
    public async Task RestartAfterStop_ReturnsToGreen()
    {
        var app = _host.CreateApp();
        using var first = _host.StartDirect();
        Assert.Equal("green", Color(app));

        _manager.MarkStopInitiatedByUs(app);
        await ProcessTerminator.StopAsync(app, null!, timeoutMs: 2000);
        Assert.True(TestProcessHost.WaitUntil(() => !ProcessTerminator.IsRunning(app)));
        Assert.Equal("gray", Color(app));

        _manager.MarkStartInitiatedByUs(app);
        using var second = AppLauncher.Start(app);
        Assert.True(TestProcessHost.WaitUntil(() => ProcessTerminator.IsRunning(app)));

        Assert.Equal("green", Color(app));
    }

    [Fact]
    public void AutoStartWithDelay_NeverRun_IsOrange()
    {
        var app = _host.CreateApp();
        app.AutoStart = true;
        app.AutoStartDelayInSeconds = 30;

        Assert.Equal("orange", Color(app));
    }

    [Fact]
    public void StatusLine_ContainsNameProcessPathAndRunningText()
    {
        var app = _host.CreateApp();

        var parts = _manager.BuildStatusLine(app, includeHeader: false, batchFormat: true).Split('|');

        Assert.Equal(app.Name, parts[0]);
        Assert.Equal(app.ProcessName, parts[1]);
        Assert.Equal(app.RestartPath, parts[2]);
        Assert.Equal("Stopped", parts[3]);
    }
}
