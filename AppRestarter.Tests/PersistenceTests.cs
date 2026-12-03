using AppRestarter.Models;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>
/// RoutineManager / RemoteAppManager / RemoteRoutineManager read and write fixed files next to the
/// executable (the test bin folder here). Serialized in one collection and cleaned up afterwards.
/// </summary>
[Collection("ConfigFiles")]
public class PersistenceTests : IDisposable
{
    private static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly string[] Files = { "routines.xml", "remote-apps.xml", "remote-routines.xml" };

    public PersistenceTests() => Cleanup();
    public void Dispose() => Cleanup();

    private static void Cleanup()
    {
        foreach (var f in Files) { try { File.Delete(Path.Combine(Dir, f)); } catch { } }
    }

    [Fact]
    public void Load_WhenFileMissing_ReturnsEmptyLists()
    {
        Assert.Empty(RoutineManager.LoadRoutines());
        Assert.Empty(RemoteAppManager.LoadRemoteApps());
        Assert.Empty(RemoteRoutineManager.LoadRemoteRoutines());
    }

    [Fact]
    public void Routines_RoundTrip_PreservesStepsWaitsAndActions()
    {
        var routine = new Routine
        {
            Name = "Opening",
            Steps =
            {
                new RoutineStep
                {
                    Description = "start it",
                    WaitConditions =
                    {
                        new WaitCondition { Type = WaitType.TimeDelay, WaitTimeSeconds = 3 },
                        new WaitCondition { Type = WaitType.AppRunning, AppId = "app-1", AppStartTimeoutSeconds = 20, AppDisplayName = "ui-only" },
                    },
                    Action = new RoutineAction { Type = ActionType.ClickArea, TargetType = TargetType.App, TargetId = "app-1", ClickX = 5, ClickY = 6, DoubleClick = true },
                },
                new RoutineStep { Action = new RoutineAction { Type = ActionType.RunScript, ScriptPath = @"C:\s.cmd" } },
            }
        };

        RoutineManager.SaveRoutines(new List<Routine> { routine });
        var loaded = RoutineManager.LoadRoutines();

        var r = Assert.Single(loaded);
        Assert.Equal(routine.Id, r.Id);
        Assert.Equal("Opening", r.Name);
        Assert.Equal(2, r.Steps.Count);
        Assert.Equal(2, r.Steps[0].WaitConditions.Count);
        Assert.Equal(WaitType.AppRunning, r.Steps[0].WaitConditions[1].Type);
        Assert.Equal(20, r.Steps[0].WaitConditions[1].AppStartTimeoutSeconds);
        Assert.Null(r.Steps[0].WaitConditions[1].AppDisplayName); // display-only, never persisted
        Assert.Equal(ActionType.ClickArea, r.Steps[0].Action.Type);
        Assert.True(r.Steps[0].Action.DoubleClick);
        Assert.Equal(@"C:\s.cmd", r.Steps[1].Action.ScriptPath);
    }

    [Fact]
    public void Routines_CorruptFile_ReturnsEmptyList()
    {
        File.WriteAllText(Path.Combine(Dir, "routines.xml"), "<not valid xml");

        Assert.Empty(RoutineManager.LoadRoutines());
    }

    [Fact]
    public void RemoteApps_RoundTrip()
    {
        var r = new RemoteAppReference
        {
            PcId = "pc-1", CachedPcName = "Stage", RemoteAppId = "remote-9", CachedName = "Arena",
            CachedProcessName = "Arena", CachedRestartPath = @"C:\Arena.exe",
        };

        RemoteAppManager.SaveRemoteApps(new List<RemoteAppReference> { r });
        var loaded = Assert.Single(RemoteAppManager.LoadRemoteApps());

        Assert.Equal(r.Id, loaded.Id);
        Assert.Equal("pc-1", loaded.PcId);
        Assert.Equal("remote-9", loaded.RemoteAppId);
        Assert.Equal(@"C:\Arena.exe", loaded.CachedRestartPath);
    }

    [Fact]
    public void RemoteRoutines_RoundTrip_AndLegacyDefaults()
    {
        var r = new RemoteRoutineReference
        {
            PcId = "pc-1", CachedPcName = "Stage", RemoteHost = "10.0.0.1", RemoteRoutineId = "rr-1", CachedName = "Show start",
        };

        RemoteRoutineManager.SaveRemoteRoutines(new List<RemoteRoutineReference> { r });
        var loaded = Assert.Single(RemoteRoutineManager.LoadRemoteRoutines());

        Assert.Equal("pc-1", loaded.PcId);
        Assert.Equal("10.0.0.1", loaded.RemoteHost);
        Assert.Equal(8090, loaded.RemotePort);
        Assert.Equal("rr-1", loaded.RemoteRoutineId);
    }
}
