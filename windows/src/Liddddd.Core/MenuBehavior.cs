namespace Liddddd.Core;

/// <summary>How the open menu reacts, apart from how it looks.</summary>
public static class MenuBehavior
{
    /// <summary>
    /// Whether choosing a row closes the menu. After the others it stays open and shows the result.
    /// </summary>
    public static bool ClosesMenu(MenuItemId id) => id
        is MenuItemId.ViewOnGitHub
        or MenuItemId.CheckAgain
        or MenuItemId.RestoreLidAction
        or MenuItemId.Quit
        or MenuItemId.QuitAndStop;

    /// <summary>Finds the next row that can be chosen, and continues at the other end.</summary>
    /// <param name="from">The current row. Null starts before the first or after the last row.</param>
    /// <param name="step">1 for down, -1 for up.</param>
    public static int? Next(IReadOnlyList<MenuItem> items, int? from, int step)
    {
        var index = from ?? (step > 0 ? -1 : items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            index = (index + step + items.Count) % items.Count;
            if (items[index].Enabled) return index;
        }
        return null;
    }

    /// <summary>Finds the row to select after the rows changed: the same one, or else the first.</summary>
    public static int? Follow(MenuItem selected, IReadOnlyList<MenuItem> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Enabled && items[i].Id == selected.Id && items[i].Value == selected.Value) return i;
        }
        return Next(items, null, 1);
    }

    /// <summary>Whether both lists have the same rows, even if their texts differ.</summary>
    public static bool HaveSameRows(IReadOnlyList<MenuItem> first, IReadOnlyList<MenuItem> second) =>
        first.Select(item => (item.Kind, item.Id)).SequenceEqual(second.Select(item => (item.Kind, item.Id)));

    /// <summary>What a screen reader says for a selected row.</summary>
    public static string SpokenText(MenuItem item) => item.Kind switch
    {
        MenuItemKind.Check => $"{item.Text}, {(item.Checked ? "checked" : "not checked")}",
        MenuItemKind.Submenu => $"{item.Text}, submenu",
        _ => item.Text,
    };

    /// <summary>What a screen reader says when the menu opens. It has the rows that cannot be selected.</summary>
    public static string SpokenSummary(IReadOnlyList<MenuItem> items) => string.Join(", ", items
        .Where(item => item.Kind is MenuItemKind.Header or MenuItemKind.Info)
        .Select(item => item.Text)
        .Prepend($"{LidddddConstants.ProductName} menu"));
}
