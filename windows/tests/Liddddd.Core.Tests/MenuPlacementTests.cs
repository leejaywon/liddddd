namespace Liddddd.Core.Tests;

public class MenuPlacementTests
{
    // A second monitor to the left of the main one, so that coordinates are negative.
    private static readonly ScreenArea WorkArea = new(-1000, 0, 0, 760);

    [Theory]
    // The cursor in a taskbar at the bottom, right, top and left, and in the middle of the screen.
    [InlineData(-100, 780, -300, 460)]
    [InlineData(20, 700, -200, 400)]
    [InlineData(-100, -20, -300, 0)]
    [InlineData(-1020, 700, -1000, 400)]
    [InlineData(-400, 500, -600, 200)]
    public void TheMenuOpensAtTheCursorAndStaysInTheWorkArea(int x, int y, int left, int top) =>
        Assert.Equal(
            new ScreenArea(left, top, left + 200, top + 300),
            MenuAnchor.For(x, y, 200, 300, WorkArea).Place(200, 300, WorkArea));

    [Theory]
    [InlineData(-100, 780, -100, 760)]
    [InlineData(-400, 305, -400, 305)]
    public void AGrowingMenuKeepsItsCorner(int x, int y, int right, int bottom)
    {
        var anchor = MenuAnchor.For(x, y, 200, 300, WorkArea);
        foreach (var (width, height) in new[] { (200, 300), (220, 304), (180, 100) })
        {
            var area = anchor.Place(width, height, WorkArea);
            Assert.Equal((right, bottom), (area.Right, area.Bottom));
        }
    }

    [Fact]
    public void AMenuBelowATaskbarAtTheTopGrowsDown()
    {
        var anchor = MenuAnchor.For(-100, -20, 200, 300, WorkArea);
        Assert.Equal(new ScreenArea(-300, 0, -100, 340), anchor.Place(200, 340, WorkArea));
    }

    [Fact]
    public void ASubmenuFlipsWhenThereIsNoRoom()
    {
        var middle = new ScreenArea(-700, 100, -500, 400);
        Assert.Equal(new ScreenArea(-512, 150, -362, 250), SubmenuPlacement.Place(middle, 150, 150, 100, 12, WorkArea));
        var atTheRight = new ScreenArea(-200, 100, 0, 400);
        Assert.Equal(
            new ScreenArea(-338, 150, -188, 250), SubmenuPlacement.Place(atTheRight, 150, 150, 100, 12, WorkArea));
        // Low rows move the submenu up.
        Assert.Equal(660, SubmenuPlacement.Place(middle, 740, 150, 100, 12, WorkArea).Top);
    }

    [Fact]
    public void ASubmenuWithoutRoomOnEitherSideCoversItsParent()
    {
        var narrow = new ScreenArea(0, 0, 300, 760);
        Assert.Equal(
            new ScreenArea(100, 10, 300, 110),
            SubmenuPlacement.Place(new(50, 0, 250, 300), 10, 200, 100, 12, narrow));
    }
}
