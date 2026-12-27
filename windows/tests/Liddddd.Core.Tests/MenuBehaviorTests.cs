namespace Liddddd.Core.Tests;

public class MenuBehaviorTests
{
    private static readonly MenuItem Separator = new(MenuItemKind.Separator);
    private static readonly MenuItem Info = new(MenuItemKind.Info, MenuItemId.Countdown, "1 hr left");
    private static readonly MenuItem Start = new(MenuItemKind.Action, MenuItemId.Start, "Start");
    private static readonly MenuItem More = new(MenuItemKind.Submenu, MenuItemId.More, "More");
    private static readonly MenuItem Quit = new(MenuItemKind.Action, MenuItemId.Quit, "Quit");

    [Fact]
    public void OnlyRowsThatLeaveTheMenuCloseIt()
    {
        Assert.Equal(
            [
                MenuItemId.RestoreLidAction, MenuItemId.CheckAgain, MenuItemId.ViewOnGitHub,
                MenuItemId.Quit, MenuItemId.QuitAndStop,
            ],
            Enum.GetValues<MenuItemId>().Where(MenuBehavior.ClosesMenu));
    }

    [Fact]
    public void ArrowsSkipRowsThatCannotBeChosenAndWrapAround()
    {
        MenuItem[] items = [Info, Start, Separator, Info, More, Quit, Info];
        Assert.Equal(1, MenuBehavior.Next(items, null, 1));
        Assert.Equal(4, MenuBehavior.Next(items, 1, 1));
        Assert.Equal(5, MenuBehavior.Next(items, 4, 1));
        Assert.Equal(1, MenuBehavior.Next(items, 5, 1));
        Assert.Equal(5, MenuBehavior.Next(items, null, -1));
        Assert.Equal(5, MenuBehavior.Next(items, 1, -1));
        Assert.Equal(1, MenuBehavior.Next(items, 4, -1));
        Assert.Null(MenuBehavior.Next([Info, Separator], null, 1));
        Assert.Null(MenuBehavior.Next([], null, -1));
    }

    [Fact]
    public void TheSelectionFollowsItsRow()
    {
        Assert.Equal(2, MenuBehavior.Follow(Start, [Info, Separator, Start, Quit]));
        // Start turned into Stop.
        Assert.Equal(1, MenuBehavior.Follow(Start, [Info, Start with { Id = MenuItemId.Stop }, Quit]));

        MenuItem[] floors = [.. new[] { 10, 20 }.Select(percent =>
            new MenuItem(MenuItemKind.Check, MenuItemId.SelectBatteryFloor, $"{percent}%") { Value = percent })];
        Assert.Equal(1, MenuBehavior.Follow(floors[1] with { Checked = true }, floors));
    }

    [Fact]
    public void RowsAreComparedWithoutTheirTexts()
    {
        Assert.True(MenuBehavior.HaveSameRows([Start, Info], [Start, Info with { Text = "59 min left" }]));
        Assert.False(MenuBehavior.HaveSameRows([Start, Info], [Start]));
        Assert.False(MenuBehavior.HaveSameRows([Start, Info], [Start, Separator]));
    }

    [Fact]
    public void SpokenTexts()
    {
        var check = new MenuItem(MenuItemKind.Check, MenuItemId.StartAtLogin, "Start at Login");
        Assert.Equal("Start at Login, not checked", MenuBehavior.SpokenText(check));
        Assert.Equal("Start at Login, checked", MenuBehavior.SpokenText(check with { Checked = true }));
        Assert.Equal("More, submenu", MenuBehavior.SpokenText(More));
        Assert.Equal("Start", MenuBehavior.SpokenText(Start));
        Assert.Equal("Liddddd menu, 1 hr left", MenuBehavior.SpokenSummary([Start, Separator, Info, Quit]));
    }
}
