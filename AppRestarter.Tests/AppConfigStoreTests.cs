using System.Drawing;
using Xunit;

namespace AppRestarter.Tests;

public class AppConfigStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aprcfg_" + Guid.NewGuid().ToString("N")[..8]);
    private string Path_ => Path.Combine(_dir, "applications.xml");

    public AppConfigStoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private void Write(string xml) => File.WriteAllText(Path_, xml);

    private void Save(AppSettings? s = null, IEnumerable<GroupDetails>? g = null,
        IEnumerable<ApplicationDetails>? a = null, IEnumerable<PcInfo>? p = null, WindowPlacement? w = null)
        => AppConfigStore.Save(Path_, s ?? new AppSettings(), w ?? new WindowPlacement(new Size(1000, 700)),
            g ?? Array.Empty<GroupDetails>(), a ?? Array.Empty<ApplicationDetails>(), p ?? Array.Empty<PcInfo>());

    // ---------- Missing / bad files ----------

    [Fact]
    public void Load_MissingFile_ReturnsNull()
    {
        Assert.Null(AppConfigStore.Load(Path_));
    }

    [Fact]
    public void Load_MalformedXml_Throws()
    {
        Write("<Root><Applications>");

        Assert.ThrowsAny<Exception>(() => AppConfigStore.Load(Path_));
    }

    [Fact]
    public void Load_EmptyRoot_ReturnsEmptyConfig_WithDefaultSettings()
    {
        Write("<Root />");

        var c = AppConfigStore.Load(Path_)!;

        Assert.False(c.HasSettings);
        Assert.Empty(c.Apps);
        Assert.Empty(c.Groups);
        Assert.Null(c.Pcs);
        Assert.Equal(2024, c.Settings.AppPort);
    }

    // ---------- Round trip ----------

    [Fact]
    public void RoundTrip_PreservesApps()
    {
        var app = new ApplicationDetails
        {
            Name = "Arena", ProcessName = "Arena", RestartPath = @"C:\Arena\Arena.exe",
            AutoStart = true, AutoStartDelayInSeconds = 15, NoWarn = true, StartMinimized = true, Enabled = false,
            GroupNames = { "Show", "Stage" },
        };
        Save(a: new[] { app });

        var loaded = Assert.Single(AppConfigStore.Load(Path_)!.Apps);

        Assert.Equal(app.Id, loaded.Id);
        Assert.Equal("Arena", loaded.Name);
        Assert.Equal(@"C:\Arena\Arena.exe", loaded.RestartPath);
        Assert.True(loaded.AutoStart);
        Assert.Equal(15, loaded.AutoStartDelayInSeconds);
        Assert.True(loaded.NoWarn);
        Assert.True(loaded.StartMinimized);
        Assert.False(loaded.Enabled);
        Assert.Equal(new[] { "Show", "Stage" }, loaded.GroupNames);
    }

    [Fact]
    public void RoundTrip_PreservesSettingsGroupsPcsAndWindowSize()
    {
        var settings = new AppSettings
        {
            AppPort = 3000, WebPort = 9000, BaseFontSize = 12.5f, AutoStartWithWindows = false,
            StartMinimized = true, CheckForUpdatesOnStart = false, Schema = "9.9.9",
        };
        Save(settings,
            g: new[] { new GroupDetails { Name = "Quiet", DontWarn = true }, new GroupDetails { Name = "Loud" } },
            p: new[] { new PcInfo { Name = "Stage", IP = "10.0.0.1", Enabled = false } },
            w: new WindowPlacement(new Size(1234, 567)));

        var c = AppConfigStore.Load(Path_)!;

        Assert.True(c.HasSettings);
        Assert.Equal(3000, c.Settings.AppPort);
        Assert.Equal(9000, c.Settings.WebPort);
        Assert.Equal(12.5f, c.Settings.BaseFontSize);
        Assert.False(c.Settings.AutoStartWithWindows);
        Assert.True(c.Settings.StartMinimized);
        Assert.False(c.Settings.CheckForUpdatesOnStart);
        Assert.Equal("9.9.9", c.Settings.Schema);
        Assert.Equal(new Size(1234, 567), c.Window!.ClientSize);
        Assert.True(c.Groups.Single(g => g.Name == "Quiet").DontWarn);
        Assert.False(c.Groups.Single(g => g.Name == "Loud").DontWarn);
        var pc = Assert.Single(c.Pcs!);
        Assert.Equal("Stage", pc.Name);
        Assert.False(pc.Enabled);
    }

    [Fact]
    public void RoundTrip_RemoteMirrorKeepsClientIp()
    {
        Save(a: new[] { new ApplicationDetails { Name = "R", ClientIP = "10.0.0.9" } });

        Assert.Equal("10.0.0.9", AppConfigStore.Load(Path_)!.Apps[0].ClientIP);
    }

    [Fact]
    public void Save_WritesToExistingTarget_AndLeavesNoTempFile()
    {
        Save(a: new[] { new ApplicationDetails { Name = "One" } });
        Save(a: new[] { new ApplicationDetails { Name = "Two" } });

        Assert.Equal("Two", AppConfigStore.Load(Path_)!.Apps.Single().Name);
        Assert.False(File.Exists(Path_ + ".tmp"));
    }

    [Fact]
    public void Save_FailureLeavesOriginalFileIntact()
    {
        Save(a: new[] { new ApplicationDetails { Name = "Keep" } });
        var before = File.ReadAllText(Path_);
        // an element name that XML rejects makes the serializer throw before the target is touched
        var bad = new ApplicationDetails { Name = "x\u0001bad" };

        Assert.ThrowsAny<Exception>(() => Save(a: new[] { bad }));

        Assert.Equal(before, File.ReadAllText(Path_));
    }

    [Fact]
    public void Save_SingleGroupNameOnly_IsWrittenAsLegacyElement()
    {
        Save(a: new[] { new ApplicationDetails { Name = "A", GroupName = "Old" } });

        Assert.Contains("<GroupName>Old</GroupName>", File.ReadAllText(Path_));
        Assert.Equal(new[] { "Old" }, AppConfigStore.Load(Path_)!.Apps[0].GroupNames);
    }

    // ---------- Settings parsing ----------

    [Fact]
    public void Load_BadOrMissingSettingValues_FallBackToDefaults()
    {
        Write("<Root><Settings><AppPort>abc</AppPort><BaseFontSize>x</BaseFontSize></Settings></Root>");

        var s = AppConfigStore.Load(Path_)!.Settings;

        Assert.Equal(2024, s.AppPort);
        Assert.Equal(8090, s.WebPort);
        Assert.Equal(9.0f, s.BaseFontSize);
        Assert.True(s.CheckForUpdatesOnStart);
        Assert.False(s.StartMinimized);
        Assert.Equal("1.2.0", s.Schema); // used to be overwritten with null when the element was missing
    }

    [Fact]
    public void Load_UpdatesTheSuppliedSettingsInstanceInPlace()
    {
        Write("<Root><Settings><AppPort>4000</AppPort></Settings></Root>");
        var shared = new AppSettings();

        var c = AppConfigStore.Load(Path_, shared)!;

        Assert.Same(shared, c.Settings);
        Assert.Equal(4000, shared.AppPort);
    }

    [Theory]
    [InlineData("0", "700")]
    [InlineData("1000", "-5")]
    [InlineData("wide", "700")]
    public void Load_InvalidWindowSize_IsIgnored(string w, string h)
    {
        Write($"<Root><Settings><MainFormWidth>{w}</MainFormWidth><MainFormHeight>{h}</MainFormHeight></Settings></Root>");

        Assert.Null(AppConfigStore.Load(Path_)!.Window);
    }

    [Theory]
    [InlineData(100, 50, false)]
    [InlineData(-1920, -300, true)] // monitor to the left of and above the main one
    public void RoundTrip_PreservesWindowPlacement(int left, int top, bool maximized)
    {
        var window = new WindowPlacement(new Size(1000, 700), new Point(left, top), maximized);
        Save(w: window);

        Assert.Equal(window, AppConfigStore.Load(Path_)!.Window);
    }

    [Fact]
    public void RoundTrip_UnknownWindowPosition_StaysUnknown()
    {
        Save(w: new WindowPlacement(new Size(1000, 700)));

        Assert.Null(AppConfigStore.Load(Path_)!.Window!.Location);
    }

    [Theory]
    [InlineData("")]                                                                 // saved by an older version
    [InlineData("<MainFormLeft>10</MainFormLeft>")]
    [InlineData("<MainFormLeft>x</MainFormLeft><MainFormTop>10</MainFormTop>")]
    public void Load_MissingOrBadWindowPosition_KeepsTheSize(string position)
    {
        Write($"<Root><Settings><MainFormWidth>900</MainFormWidth><MainFormHeight>650</MainFormHeight>{position}</Settings></Root>");

        Assert.Equal(new WindowPlacement(new Size(900, 650)), AppConfigStore.Load(Path_)!.Window);
    }

    [Fact]
    public void LegacySettingsFile_OverridesPortFontAndTimeout()
    {
        var legacy = Path.Combine(_dir, "Settings.xml");
        File.WriteAllText(legacy, "<Root><AppPort>3333</AppPort><TimeoutMs>1500</TimeoutMs></Root>");
        var settings = new AppSettings { BaseFontSize = 11f };
        int timeout = 8000;

        AppConfigStore.ApplyLegacySettingsFile(legacy, settings, ref timeout);

        Assert.Equal(3333, settings.AppPort);
        Assert.Equal(11f, settings.BaseFontSize); // not in the file: unchanged
        Assert.Equal(1500, timeout);
    }

    [Fact]
    public void LegacySettingsFile_Missing_ChangesNothing()
    {
        var settings = new AppSettings();
        int timeout = 8000;

        AppConfigStore.ApplyLegacySettingsFile(Path.Combine(_dir, "nope.xml"), settings, ref timeout);

        Assert.Equal(2024, settings.AppPort);
        Assert.Equal(8000, timeout);
    }

    // ---------- App parsing / old formats ----------

    [Fact]
    public void Load_OldSingleGroupName_BecomesGroupNames()
    {
        Write("<Root><Applications><Application><Name>A</Name><GroupName>Show</GroupName></Application></Applications></Root>");

        var app = AppConfigStore.Load(Path_)!.Apps.Single();

        Assert.Equal("Show", app.GroupName);
        Assert.Equal(new[] { "Show" }, app.GroupNames);
    }

    [Fact]
    public void Load_GroupNameAndGroupsList_AreMergedWithoutCaseInsensitiveDuplicates()
    {
        Write("<Root><Applications><Application><Name>A</Name><GroupName>Show</GroupName>" +
              "<Groups><Group>SHOW</Group><Group>Stage</Group><Group> </Group></Groups></Application></Applications></Root>");

        var app = AppConfigStore.Load(Path_)!.Apps.Single();

        Assert.Equal(new[] { "Show", "Stage" }, app.GroupNames);
    }

    [Fact]
    public void Load_AppWithoutId_GetsAGeneratedId_AndDefaults()
    {
        Write("<Root><Applications><Application><Name>A</Name></Application></Applications></Root>");

        var app = AppConfigStore.Load(Path_)!.Apps.Single();

        Assert.False(string.IsNullOrWhiteSpace(app.Id));
        Assert.True(app.Enabled);
        Assert.False(app.AutoStart);
        Assert.Equal(0, app.AutoStartDelayInSeconds);
        Assert.Equal("", app.ProcessName);
    }

    [Fact]
    public void Load_PcsWithoutIdAreGivenOne_AndIncompleteOnesAreDropped()
    {
        Write("<Root><Systems>" +
              "<PC><Name>Ok</Name><IP>10.0.0.1</IP></PC>" +
              "<PC><Name>NoIp</Name></PC>" +
              "<PC><IP>10.0.0.3</IP></PC>" +
              "</Systems></Root>");

        var pc = Assert.Single(AppConfigStore.Load(Path_)!.Pcs!);

        Assert.Equal("Ok", pc.Name);
        Assert.False(string.IsNullOrWhiteSpace(pc.Id));
        Assert.True(pc.Enabled);
    }

    [Fact]
    public void Load_NoSystemsElement_ReturnsNullPcList_SoCallersKeepTheirs()
    {
        Write("<Root><Applications /></Root>");

        Assert.Null(AppConfigStore.Load(Path_)!.Pcs);
    }
}
