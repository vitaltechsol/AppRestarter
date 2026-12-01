using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace AppRestarter.Tests;

[Collection("ConfigFiles")]
public class RoutineAutoStartTests : IDisposable
{
    private static readonly string FilePath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "routine-autostart-settings.xml");

    public RoutineAutoStartTests() => Cleanup();
    public void Dispose() => Cleanup();
    private static void Cleanup() { try { File.Delete(FilePath); } catch { } }

    [Fact]
    public void NoFile_MeansNothingAutoStarts()
    {
        Assert.Empty(RoutineAutoStartManager.LoadAutoStartSettings());
        Assert.False(RoutineAutoStartManager.GetAutoStart("r1"));
    }

    [Fact]
    public void SetAutoStart_PersistsAcrossLoads()
    {
        RoutineAutoStartManager.SetAutoStart("r1", true);
        RoutineAutoStartManager.SetAutoStart("r2", true);

        Assert.True(RoutineAutoStartManager.GetAutoStart("r1"));
        Assert.True(RoutineAutoStartManager.GetAutoStart("r2"));
        Assert.False(RoutineAutoStartManager.GetAutoStart("r3"));
    }

    [Fact]
    public void DisablingAutoStart_RemovesTheEntry_WithoutAffectingOthers()
    {
        RoutineAutoStartManager.SetAutoStart("r1", true);
        RoutineAutoStartManager.SetAutoStart("r2", true);

        RoutineAutoStartManager.SetAutoStart("r1", false);

        Assert.False(RoutineAutoStartManager.GetAutoStart("r1"));
        Assert.True(RoutineAutoStartManager.GetAutoStart("r2"));
        Assert.DoesNotContain("r1", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Save_OnlyWritesEnabledEntries()
    {
        RoutineAutoStartManager.SaveAutoStartSettings(new Dictionary<string, bool> { ["on"] = true, ["off"] = false });

        var loaded = RoutineAutoStartManager.LoadAutoStartSettings();

        Assert.Equal(new[] { "on" }, loaded.Keys);
    }

    [Fact]
    public void CorruptFile_IsTreatedAsEmpty()
    {
        File.WriteAllText(FilePath, "<<<garbage");

        Assert.Empty(RoutineAutoStartManager.LoadAutoStartSettings());
    }

    [Fact]
    public void EntriesWithMissingIdOrBadBool_AreHandled()
    {
        File.WriteAllText(FilePath,
            "<RoutineAutoStartSettings>" +
            "<Routine><AutoStart>true</AutoStart></Routine>" +
            "<Routine><Id>a</Id><AutoStart>maybe</AutoStart></Routine>" +
            "<Routine><Id>b</Id><AutoStart>true</AutoStart></Routine>" +
            "</RoutineAutoStartSettings>");

        var loaded = RoutineAutoStartManager.LoadAutoStartSettings();

        Assert.False(loaded["a"]);
        Assert.True(loaded["b"]);
        Assert.Equal(2, loaded.Count);
    }
}

/// <summary>LAN discovery protocol (UDP). Uses the real discovery port on loopback.</summary>
[Collection("DiscoveryPort")]
public class PcDiscoveryTests
{
    [Fact]
    public async Task Listener_RepliesToDiscoveryRequest_WithHostnameAndIp()
    {
        using var service = new PcDiscoveryService();
        service.StartListening();

        using var client = new UdpClient();
        var request = Encoding.UTF8.GetBytes("APPRESTARTERDISC");
        await client.SendAsync(request, request.Length, new IPEndPoint(IPAddress.Loopback, PcDiscoveryService.DiscoveryPort));

        using var cts = new CancellationTokenSource(3000);
        var reply = await client.ReceiveAsync(cts.Token);
        var parts = Encoding.UTF8.GetString(reply.Buffer).Split('|');

        Assert.Equal("APPRESTARTERHERE", parts[0]);
        Assert.False(string.IsNullOrWhiteSpace(parts[1]));          // hostname
        Assert.True(IPAddress.TryParse(parts[2], out _));            // ip
    }

    [Fact]
    public async Task Listener_IgnoresOtherMessages()
    {
        using var service = new PcDiscoveryService();
        service.StartListening();

        using var client = new UdpClient();
        var junk = Encoding.UTF8.GetBytes("hello");
        await client.SendAsync(junk, junk.Length, new IPEndPoint(IPAddress.Loopback, PcDiscoveryService.DiscoveryPort));

        using var cts = new CancellationTokenSource(500);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await client.ReceiveAsync(cts.Token));
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var service = new PcDiscoveryService();
        service.StartListening();

        service.Dispose();
        service.Dispose();
    }

    [Fact]
    public void LocalIp_IsAValidAddress()
    {
        Assert.True(IPAddress.TryParse(PcDiscoveryService.GetLocalIPAddress(), out _));
    }

    [Fact]
    public async Task Discover_NeverReturnsThisMachine()
    {
        using var service = new PcDiscoveryService();
        service.StartListening();

        var peers = await PcDiscoveryService.DiscoverPeersAsync(timeoutMs: 800);

        Assert.DoesNotContain(peers, p => p.IP == PcDiscoveryService.GetLocalIPAddress());
    }
}
