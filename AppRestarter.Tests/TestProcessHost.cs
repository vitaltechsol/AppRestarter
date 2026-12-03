using System.Diagnostics;

namespace AppRestarter.Tests;

/// <summary>
/// Creates a uniquely-named long-running executable (a copy of cmd.exe, which stays open without arguments) so tests can
/// start/stop a real process without touching anything else on the machine.
/// </summary>
public sealed class TestProcessHost : IDisposable
{
    public string Directory { get; }
    public string ExePath { get; }
    public string ProcessName { get; }

    public TestProcessHost()
    {
        ProcessName = "aprtest_" + Guid.NewGuid().ToString("N")[..10];
        Directory = Path.Combine(Path.GetTempPath(), ProcessName);
        System.IO.Directory.CreateDirectory(Directory);
        ExePath = Path.Combine(Directory, ProcessName + ".exe");

        var src = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        File.Copy(src, ExePath);
    }

    public ApplicationDetails CreateApp() => new()
    {
        Name = "Test " + ProcessName,
        ProcessName = ProcessName,
        RestartPath = ExePath,
    };

    /// <summary>Starts the copied exe directly (cmd /k waits for input until killed).</summary>
    public Process StartDirect()
    {
        var p = Process.Start(new ProcessStartInfo
        {
            FileName = ExePath,
            Arguments = "/k",
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        WaitUntil(() => Process.GetProcessesByName(ProcessName).Length > 0);
        return p;
    }

    public int RunningCount => Process.GetProcessesByName(ProcessName).Length;

    public static bool WaitUntil(Func<bool> condition, int timeoutMs = 10000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            Thread.Sleep(50);
        }
        return condition();
    }

    public void Dispose()
    {
        foreach (var p in Process.GetProcessesByName(ProcessName))
        {
            try { p.Kill(); p.WaitForExit(2000); } catch { }
            p.Dispose();
        }
        try { System.IO.Directory.Delete(Directory, true); } catch { }
    }
}

/// <summary>
/// Creating a WinForms Control on a test thread installs a WindowsFormsSynchronizationContext there.
/// With no message pump, every later `await` on that thread never resumes (the test hangs).
/// Create it on a pool thread instead.
/// </summary>
public static class TestControl
{
    public static Control Create() => Task.Run(() => new Control()).GetAwaiter().GetResult();
}
