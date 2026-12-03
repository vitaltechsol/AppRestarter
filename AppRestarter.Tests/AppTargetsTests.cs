using AppRestarter.Models;
using Xunit;

namespace AppRestarter.Tests;

/// <summary>Local vs remote app reference resolution used by routines.</summary>
public class AppTargetsTests
{
    private static readonly PcInfo Pc1 = new() { Id = "pc-1", Name = "Stage", IP = "10.0.0.1" };
    private static readonly PcInfo Pc2 = new() { Id = "pc-2", Name = "Booth", IP = "10.0.0.2" };

    private static ApplicationDetails Local(string name, string id = null!) =>
        new() { Id = id ?? Guid.NewGuid().ToString(), Name = name, ProcessName = name.ToLower(), RestartPath = @"C:\apps\" + name + ".exe" };

    private static ApplicationDetails Mirror(string name, string ip) =>
        new() { Name = name, ClientIP = ip, ProcessName = name.ToLower(), RestartPath = @"C:\remote\" + name + ".exe" };

    private static RemoteAppReference Ref(string name, PcInfo pc, string id = null!) =>
        new() { Id = id ?? Guid.NewGuid().ToString(), PcId = pc.Id, CachedName = name, CachedPcName = pc.Name,
                CachedProcessName = name.ToLower(), CachedRestartPath = @"C:\remote\" + name + ".exe" };

    // ---- Build ----

    [Fact]
    public void Build_LabelsLocalAppsAsThisPc_AndRemoteWithPcName()
    {
        var local = Local("Notepad");
        var r = Ref("Resolume", Pc1);

        var items = AppTargets.Build(new[] { local }, new[] { Pc1 }, new[] { r });

        Assert.Contains(items, i => i.ToString() == "Notepad (This PC)" && i.Value == local.Id);
        Assert.Contains(items, i => i.ToString() == "Resolume (Stage)" && i.Value == r.Id);
    }

    [Fact]
    public void Build_SkipsLegacyMirror_WhenBackedByReference()
    {
        var mirror = Mirror("Resolume", Pc1.IP);
        var r = Ref("Resolume", Pc1);

        var items = AppTargets.Build(new[] { mirror }, new[] { Pc1 }, new[] { r });

        Assert.Single(items);
        Assert.Equal(r.Id, items[0].Value);
    }

    [Fact]
    public void Build_KeepsLegacyMirror_WhenNotBackedByReference()
    {
        var mirror = Mirror("Resolume", Pc1.IP);

        var items = AppTargets.Build(new[] { mirror }, new[] { Pc1 }, Array.Empty<RemoteAppReference>());

        Assert.Single(items);
        Assert.Equal("Resolume (Stage)", items[0].ToString());
    }

    [Fact]
    public void Build_UnknownPc_FallsBackToCachedNameThenUnknown()
    {
        var withCache = new RemoteAppReference { PcId = "gone", CachedName = "A", CachedPcName = "OldName" };
        var noCache = new RemoteAppReference { PcId = "gone", CachedName = "B" };

        var items = AppTargets.Build(Array.Empty<ApplicationDetails>(), Array.Empty<PcInfo>(), new[] { withCache, noCache });

        Assert.Contains(items, i => i.ToString() == "A (OldName)");
        Assert.Contains(items, i => i.ToString() == "B (Unknown PC)");
    }

    [Fact]
    public void Build_SkipsReferencesWithoutName_AndSortsResult()
    {
        var items = AppTargets.Build(
            new[] { Local("Zed"), Local("alpha") },
            new[] { Pc1 },
            new[] { new RemoteAppReference { PcId = Pc1.Id, CachedName = "" } });

        Assert.Equal(new[] { "alpha (This PC)", "Zed (This PC)" }, items.Select(i => i.ToString()));
    }

    // ---- Resolve ----

    [Fact]
    public void Resolve_ByLocalAppId()
    {
        var local = Local("Notepad");

        var result = AppTargets.Resolve(local.Id, new[] { local }, new[] { Pc1 }, Array.Empty<RemoteAppReference>());

        Assert.Same(local, result);
        Assert.True(string.IsNullOrWhiteSpace(result.ClientIP));
    }

    [Fact]
    public void Resolve_ReferenceWithoutMirror_BuildsRemoteAppFromCachedData()
    {
        var r = Ref("Resolume", Pc1);

        var result = AppTargets.Resolve(r.Id, Array.Empty<ApplicationDetails>(), new[] { Pc1 }, new[] { r });

        Assert.NotNull(result);
        Assert.Equal("10.0.0.1", result.ClientIP);
        Assert.Equal("Resolume", result.Name);
        Assert.Equal("resolume", result.ProcessName);
        Assert.Equal(@"C:\remote\Resolume.exe", result.RestartPath);
    }

    [Fact]
    public void Resolve_ReferenceWithMirror_ReturnsTheMirror()
    {
        var mirror = Mirror("Resolume", Pc1.IP);
        var r = Ref("Resolume", Pc1);

        Assert.Same(mirror, AppTargets.Resolve(r.Id, new[] { mirror }, new[] { Pc1 }, new[] { r }));
    }

    [Fact]
    public void Resolve_ReferenceToDeletedPc_ReturnsNull()
    {
        var r = Ref("Resolume", Pc1);

        Assert.Null(AppTargets.Resolve(r.Id, Array.Empty<ApplicationDetails>(), Array.Empty<PcInfo>(), new[] { r }));
    }

    [Fact]
    public void Resolve_SameNameOnTwoPcs_PicksTheReferencedPc()
    {
        var r1 = Ref("Calc", Pc1);
        var r2 = Ref("Calc", Pc2);
        var refs = new[] { r1, r2 };
        var pcs = new[] { Pc1, Pc2 };

        Assert.Equal("10.0.0.1", AppTargets.Resolve(r1.Id, Array.Empty<ApplicationDetails>(), pcs, refs).ClientIP);
        Assert.Equal("10.0.0.2", AppTargets.Resolve(r2.Id, Array.Empty<ApplicationDetails>(), pcs, refs).ClientIP);
    }

    [Fact]
    public void Resolve_LegacyName_FindsApp()
    {
        var local = Local("Notepad");

        Assert.Same(local, AppTargets.Resolve("Notepad", new[] { local }, new[] { Pc1 }, Array.Empty<RemoteAppReference>()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("does-not-exist")]
    public void Resolve_BlankOrUnknownKey_ReturnsNull(string? key)
    {
        Assert.Null(AppTargets.Resolve(key!, new[] { Local("x") }, new[] { Pc1 }, Array.Empty<RemoteAppReference>()));
    }

    [Fact]
    public void DisplayName_UsesCachedName_ThenResolved_ThenRawKey()
    {
        var r = Ref("Resolume", Pc1);
        var local = Local("Notepad");
        var apps = new[] { local };

        Assert.Equal("Resolume", AppTargets.DisplayName(r.Id, apps, new[] { Pc1 }, new[] { r }));
        Assert.Equal("Notepad", AppTargets.DisplayName(local.Id, apps, new[] { Pc1 }, new[] { r }));
        Assert.Equal("mystery", AppTargets.DisplayName("mystery", apps, new[] { Pc1 }, new[] { r }));
    }

    // ---- Migration ----

    private static Routine RoutineWith(string targetId, string waitAppId)
        => new()
        {
            Name = "r",
            Steps =
            {
                new RoutineStep
                {
                    Action = new RoutineAction { Type = ActionType.Start, TargetType = TargetType.App, TargetId = targetId },
                    WaitConditions = { new WaitCondition { Type = WaitType.AppRunning, AppId = waitAppId } },
                }
            }
        };

    [Fact]
    public void Migrate_ConvertsNames_ToIds_ForLocalAndRemote()
    {
        var local = Local("Notepad");
        var mirror = Mirror("Resolume", Pc1.IP);
        var r = Ref("Resolume", Pc1);
        var routine = RoutineWith("Notepad", "Resolume");

        bool changed = AppTargets.MigrateRoutineReferences(new[] { routine }, new[] { local, mirror }, new[] { Pc1 }, new[] { r });

        Assert.True(changed);
        Assert.Equal(local.Id, routine.Steps[0].Action.TargetId);
        Assert.Equal(r.Id, routine.Steps[0].WaitConditions[0].AppId);
    }

    [Fact]
    public void Migrate_IsIdempotent_AndLeavesUnknownAlone()
    {
        var local = Local("Notepad");
        var routine = RoutineWith(local.Id, "ghost");

        bool changed = AppTargets.MigrateRoutineReferences(new[] { routine }, new[] { local }, new[] { Pc1 }, Array.Empty<RemoteAppReference>());

        Assert.False(changed);
        Assert.Equal(local.Id, routine.Steps[0].Action.TargetId);
        Assert.Equal("ghost", routine.Steps[0].WaitConditions[0].AppId);
    }

    [Fact]
    public void Migrate_DoesNotTouchPcOrGroupTargets()
    {
        var routine = RoutineWith("Notepad", "x");
        routine.Steps[0].Action.TargetType = TargetType.PC;

        AppTargets.MigrateRoutineReferences(new[] { routine }, new[] { Local("Notepad") }, new[] { Pc1 }, Array.Empty<RemoteAppReference>());

        Assert.Equal("Notepad", routine.Steps[0].Action.TargetId);
    }

    // ---- Suspected bug ----

    [Fact]
    public void Build_SameNameOnTwoPcs_ValuesResolveToTheirOwnPc()
    {
        var a = Mirror("Calc", Pc1.IP);
        var b = Mirror("Calc", Pc2.IP);
        var apps = new[] { a, b };
        var pcs = new[] { Pc1, Pc2 };

        var items = AppTargets.Build(apps, pcs, Array.Empty<RemoteAppReference>());

        Assert.Equal(2, items.Count);
        var booth = items.Single(i => i.ToString() == "Calc (Booth)");
        Assert.Equal("10.0.0.2", AppTargets.Resolve(booth.Value, apps, pcs, Array.Empty<RemoteAppReference>()).ClientIP);
    }
}
