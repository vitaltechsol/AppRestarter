using System.Drawing;
using Xunit;

namespace AppRestarter.Tests;

public class WindowPlacementTests
{
    private static readonly Rectangle Primary = new(0, 0, 1920, 1040);
    private static readonly Rectangle LeftMonitor = new(-1920, 0, 1920, 1080);

    private static Rectangle Ensure(Rectangle bounds, params Rectangle[] others)
        => WindowPlacement.EnsureVisible(bounds, Primary, others.Prepend(Primary));

    [Theory]
    [InlineData(100, 100)]
    [InlineData(-8, 0)]       // snapped to the left edge: the invisible border is off screen
    [InlineData(1800, 500)]   // mostly off the right edge, but can still be dragged
    [InlineData(500, 1000)]   // mostly below the bottom, but can still be dragged
    public void EnsureVisible_ReachableWindow_IsNotMoved(int x, int y)
    {
        var bounds = new Rectangle(x, y, 800, 600);

        Assert.Equal(bounds, Ensure(bounds));
    }

    [Fact]
    public void EnsureVisible_NegativePositionOnAConnectedMonitor_IsNotMoved()
    {
        var bounds = new Rectangle(-1500, 200, 800, 600);

        Assert.Equal(bounds, Ensure(bounds, LeftMonitor));
    }

    [Theory]
    [InlineData(-1500, 200)]     // monitor was removed
    [InlineData(-32000, -32000)] // position of a minimized window
    [InlineData(1900, 100)]      // only a sliver is left
    [InlineData(100, -200)]      // body is visible but the title bar is above the screen
    [InlineData(100, 1035)]      // title bar is behind the taskbar
    public void EnsureVisible_UnreachableWindow_IsCenteredOnPrimary(int x, int y)
    {
        Assert.Equal(new Rectangle(560, 220, 800, 600), Ensure(new Rectangle(x, y, 800, 600)));
    }

    [Fact]
    public void EnsureVisible_MovedWindowThatIsTooBig_IsShrunkToFit()
    {
        Assert.Equal(Primary, Ensure(new Rectangle(5000, 0, 3000, 2000)));
    }

    [Fact]
    public void CenterIn_UsesTheOriginOfTheArea()
    {
        Assert.Equal(new Rectangle(-1360, 240, 800, 600), WindowPlacement.CenterIn(LeftMonitor, new Size(800, 600)));
    }
}
