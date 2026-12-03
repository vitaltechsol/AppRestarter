using System.Xml.Linq;
using Xunit;

namespace AppRestarter.Tests;

public class GroupManagerTests
{
    private static XElement NewRoot() => new("Root");

    private static XElement RootWithApp(string groupName, params string[] groups)
        => new("Root",
            new XElement("Groups",
                new XElement("Group", new XAttribute("Name", "A")),
                new XElement("Group", new XAttribute("Name", "B"))),
            new XElement("Applications",
                new XElement("Application",
                    new XElement("Name", "App1"),
                    new XElement("GroupName", groupName),
                    new XElement("Groups", groups.Select(g => new XElement("Group", g))))));

    [Fact]
    public void AddGroup_IsCaseInsensitiveUnique_AndSorted()
    {
        var root = NewRoot();

        GroupManager.AddGroup(root, "Zeta");
        GroupManager.AddGroup(root, "alpha");
        GroupManager.AddGroup(root, "ZETA");
        GroupManager.AddGroup(root, "  ");

        Assert.Equal(new[] { "alpha", "Zeta" }, GroupManager.LoadGroups(root));
    }

    [Fact]
    public void GroupDetails_RoundTripsDontWarn()
    {
        var root = NewRoot();
        GroupManager.SaveGroupDetails(root, new[]
        {
            new GroupDetails { Name = "Quiet", DontWarn = true },
            new GroupDetails { Name = "Loud" },
        });

        Assert.True(GroupManager.GetGroupDetails(root, "quiet")!.DontWarn);
        Assert.False(GroupManager.GetGroupDetails(root, "Loud")!.DontWarn);
        Assert.Null(GroupManager.GetGroupDetails(root, "missing"));
    }

    [Fact]
    public void RenameGroup_UpdatesGroupList_AndAppMemberships()
    {
        var root = RootWithApp("A", "A", "B");

        GroupManager.RenameGroup(root, "A", "Renamed");

        Assert.Contains("Renamed", GroupManager.LoadGroups(root));
        Assert.DoesNotContain("A", GroupManager.LoadGroups(root));
        var app = root.Element("Applications")!.Element("Application")!;
        Assert.Equal("Renamed", (string?)app.Element("GroupName"));
        Assert.Equal(new[] { "Renamed", "B" }, app.Element("Groups")!.Elements("Group").Select(e => e.Value));
    }

    [Fact]
    public void UpdateGroup_Rename_UpdatesApps()
    {
        var root = RootWithApp("A", "A");

        GroupManager.UpdateGroup(root, "A", new GroupDetails { Name = "A2", DontWarn = true });

        Assert.True(GroupManager.GetGroupDetails(root, "A2")!.DontWarn);
        Assert.Equal("A2", (string?)root.Element("Applications")!.Element("Application")!.Element("GroupName"));
    }

    [Fact]
    public void RemoveGroup_ClearAppsGroup_ClearsLegacyGroupName()
    {
        var root = RootWithApp("A");

        GroupManager.RemoveGroup(root, "A", clearAppsGroup: true);

        Assert.DoesNotContain("A", GroupManager.LoadGroups(root));
        Assert.Null(root.Element("Applications")!.Element("Application")!.Element("GroupName"));
    }

    // ---- Suspected bugs (skipped so the suite stays green; remove Skip to reproduce) ----

    [Fact]
    public void RenameGroup_KeepsDontWarnOnOtherGroups()
    {
        var root = NewRoot();
        GroupManager.SaveGroupDetails(root, new[]
        {
            new GroupDetails { Name = "Quiet", DontWarn = true },
            new GroupDetails { Name = "Other" },
        });

        GroupManager.RenameGroup(root, "Other", "Other2");

        Assert.True(GroupManager.GetGroupDetails(root, "Quiet")!.DontWarn);
    }

    [Fact]
    public void RemoveGroup_KeepsDontWarnOnRemainingGroups()
    {
        var root = NewRoot();
        GroupManager.SaveGroupDetails(root, new[]
        {
            new GroupDetails { Name = "Quiet", DontWarn = true },
            new GroupDetails { Name = "Gone" },
        });

        GroupManager.RemoveGroup(root, "Gone");

        Assert.True(GroupManager.GetGroupDetails(root, "Quiet")!.DontWarn);
    }

    [Fact]
    public void RemoveGroup_ClearAppsGroup_AlsoClearsMultiGroupMembership()
    {
        var root = RootWithApp("A", "A", "B");

        GroupManager.RemoveGroup(root, "A", clearAppsGroup: true);

        var members = root.Element("Applications")!.Element("Application")!.Element("Groups")!
            .Elements("Group").Select(e => e.Value);
        Assert.DoesNotContain("A", members);
    }
}
