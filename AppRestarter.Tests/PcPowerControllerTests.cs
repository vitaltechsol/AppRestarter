using Xunit;

namespace AppRestarter.Tests;

public class PcTests
{
    [Fact]
    public void NewPc_HasDefaults()
    {
        var pc = new PcInfo();

        Assert.False(string.IsNullOrWhiteSpace(pc.Id));
        Assert.True(pc.Enabled);
        Assert.Equal("", pc.Name);
        Assert.Equal("", pc.IP);
    }

    [Fact]
    public void NewPcs_GetUniqueIds()
    {
        Assert.NotEqual(new PcInfo().Id, new PcInfo().Id);
    }

    [Fact]
    public async Task Restart_SendsPcRestartCommand_ToThePc()
    {
        using var server = new FakeAppServer();
        var pc = new PcInfo { Name = "Stage", IP = "127.0.0.1" };
        var log = new List<string>();

        await PcPowerController.RestartAsync(pc, server.Port, log.Add);

        Assert.True(server.WaitForRequests(1));
        var msg = FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]);
        Assert.Equal(RemoteActionType.PcRestart, msg.ActionType);
        Assert.Equal("127.0.0.1", msg.ClientIP);
        Assert.Contains(log, l => l.Contains("PcRestart"));
    }

    [Fact]
    public async Task Shutdown_SendsPcShutdownCommand_ToThePc()
    {
        using var server = new FakeAppServer();
        var pc = new PcInfo { Name = "Stage", IP = "127.0.0.1" };

        await PcPowerController.ShutdownAsync(pc, server.Port, null!);

        Assert.True(server.WaitForRequests(1));
        var msg = FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]);
        Assert.Equal(RemoteActionType.PcShutdown, msg.ActionType);
    }

    [Fact]
    public async Task Restart_WhenPcUnreachable_LogsFailure_AndDoesNotThrow()
    {
        int closedPort;
        using (var probe = new FakeAppServer()) closedPort = probe.Port; // nothing listens afterwards
        var pc = new PcInfo { Name = "Offline", IP = "127.0.0.1" };
        var log = new List<string>();

        await PcPowerController.RestartAsync(pc, closedPort, log.Add);

        Assert.Contains(log, l => l.StartsWith("Failed sending PC"));
    }

    [Fact]
    public async Task Restart_PcNameIsPartOfTheMessage()
    {
        // Regression: Name used to lack [DataMember], so the receiving PC
        // never learns which PC/app the command was meant for by name.
        using var server = new FakeAppServer();
        var pc = new PcInfo { Name = "Stage", IP = "127.0.0.1" };

        await PcPowerController.RestartAsync(pc, server.Port, null!);

        Assert.True(server.WaitForRequests(1));
        var msg = FakeAppServer.Deserialize<ApplicationDetails>(server.Requests[0]);
        Assert.Equal("Stage", msg.Name);
    }
}
