using AppRestarter.Models;
using Xunit;

namespace AppRestarter.Tests;

public class UuidMigrationTests
{
    private static UuidMigration.Result Run(
        List<PcInfo>? pcs = null, List<ApplicationDetails>? apps = null,
        List<RemoteRoutineReference>? rr = null, List<RemoteAppReference>? ra = null)
        => UuidMigration.Run(pcs ?? new(), apps ?? new(), rr ?? new(), ra ?? new());

    [Fact]
    public void NothingToMigrate_ReportsNoChange()
    {
        var pcs = new List<PcInfo> { new() { Name = "A", IP = "10.0.0.1" } };
        var apps = new List<ApplicationDetails> { new() { Name = "Local" } };

        var result = Run(pcs, apps);

        Assert.False(result.AnyChange);
        Assert.False(result.RemoteAppsAdded);
    }

    [Fact]
    public void PcWithoutId_GetsOne()
    {
        var pcs = new List<PcInfo> { new() { Id = "", Name = "A", IP = "10.0.0.1" } };

        var result = Run(pcs);

        Assert.True(result.AnyChange);
        Assert.False(string.IsNullOrWhiteSpace(pcs[0].Id));
    }

    [Fact]
    public void RemoteRoutine_RemoteHost_IsMappedToExistingPc()
    {
        var pc = new PcInfo { Id = "pc-1", Name = "Stage", IP = "10.0.0.1" };
        var rr = new RemoteRoutineReference { RemoteHost = "10.0.0.1" };

        var result = Run(new() { pc }, rr: new() { rr });

        Assert.True(result.AnyChange);
        Assert.Equal("pc-1", rr.PcId);
        Assert.Equal("Stage", rr.CachedPcName);
    }

    [Fact]
    public void RemoteRoutine_WithUnknownHost_CreatesAPc()
    {
        var pcs = new List<PcInfo>();
        var rr = new RemoteRoutineReference { RemoteHost = "10.0.0.7" };

        Run(pcs, rr: new() { rr });

        var created = Assert.Single(pcs);
        Assert.Equal("10.0.0.7", created.IP);
        Assert.Equal(created.Id, rr.PcId);
    }

    [Fact]
    public void RemoteRoutine_WithPcIdAlready_IsLeftAlone()
    {
        var rr = new RemoteRoutineReference { PcId = "keep", RemoteHost = "10.0.0.1" };

        var result = Run(rr: new() { rr });

        Assert.False(result.AnyChange);
        Assert.Equal("keep", rr.PcId);
    }

    [Fact]
    public void RemoteRoutine_WithoutHostOrPc_IsSkipped()
    {
        var rr = new RemoteRoutineReference();

        Assert.False(Run(rr: new() { rr }).AnyChange);
        Assert.Null(rr.PcId);
    }

    [Fact]
    public void AppWithClientIp_GetsRemoteReference_AndStaysInAppList()
    {
        var pc = new PcInfo { Id = "pc-1", Name = "Stage", IP = "10.0.0.1" };
        var app = new ApplicationDetails { Name = "Arena", ProcessName = "Arena", RestartPath = @"C:\Arena.exe", ClientIP = "10.0.0.1" };
        var apps = new List<ApplicationDetails> { app };
        var refs = new List<RemoteAppReference>();

        var result = Run(new() { pc }, apps, ra: refs);

        Assert.True(result.AnyChange);
        Assert.True(result.RemoteAppsAdded);
        Assert.Contains(app, apps); // remains the TCP fallback until its remote id is resolved
        var r = Assert.Single(refs);
        Assert.Equal("pc-1", r.PcId);
        Assert.Equal("Stage", r.CachedPcName);
        Assert.Equal("Arena", r.CachedName);
        Assert.Equal(@"C:\Arena.exe", r.CachedRestartPath);
        Assert.Null(r.RemoteAppId);
    }

    [Fact]
    public void AppWithUnknownClientIp_CreatesPcAndReference()
    {
        var pcs = new List<PcInfo>();
        var refs = new List<RemoteAppReference>();

        Run(pcs, new() { new ApplicationDetails { Name = "X", ClientIP = "10.9.9.9" } }, ra: refs);

        Assert.Equal("10.9.9.9", Assert.Single(pcs).IP);
        Assert.Equal(pcs[0].Id, Assert.Single(refs).PcId);
    }

    [Fact]
    public void RunningTwice_DoesNotDuplicateReferences()
    {
        var pcs = new List<PcInfo>();
        var apps = new List<ApplicationDetails> { new() { Name = "X", ClientIP = "10.9.9.9" } };
        var refs = new List<RemoteAppReference>();

        Run(pcs, apps, ra: refs);
        var second = Run(pcs, apps, ra: refs);

        Assert.Single(refs);
        Assert.Single(pcs);
        Assert.False(second.AnyChange);
    }

    [Fact]
    public void SameNameOnDifferentPcs_GetSeparateReferences_AndEmptyProcessNamesDoNotCollapse()
    {
        var apps = new List<ApplicationDetails>
        {
            new() { Name = "A", ProcessName = "", ClientIP = "10.0.0.1" },
            new() { Name = "B", ProcessName = "", ClientIP = "10.0.0.1" },
            new() { Name = "A", ProcessName = "", ClientIP = "10.0.0.2" },
        };
        var refs = new List<RemoteAppReference>();

        Run(apps: apps, ra: refs);

        Assert.Equal(3, refs.Count);
    }

    [Fact]
    public void LocalApps_AreNeverMigrated()
    {
        var refs = new List<RemoteAppReference>();

        Run(apps: new() { new ApplicationDetails { Name = "L", ClientIP = "" }, new ApplicationDetails { Name = "M", ClientIP = null } }, ra: refs);

        Assert.Empty(refs);
    }
}
