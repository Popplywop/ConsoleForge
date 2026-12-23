using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Gallery;

/// <summary>List page component. Signals the last picked item as its result.</summary>
[DispatchUpdate, Component]
public sealed partial class ListPageComponent : IComponent<string>
{
    /// <summary>The marked row; -1, as the page opens, marks none until the first Down.</summary>
    public int SelectedIndex { get; init; } = -1;
    public int ScrollOffset { get; init; } = 0;
    public string LastPicked { get; init; } = "";
    public string? Result { get; init; } = null;

    /// <summary>Rows the list shows, from its <see cref="RegionChangedMsg"/>; 0 until laid out.</summary>
    public int ViewportHeight { get; init; } = 0;

    internal const string ListKey = "gallery-list";

    internal static readonly string[] Items = [
        "Apple", "Banana", "Cherry", "Date", "Elderberry",
        "Fig", "Grape", "Honeydew", "Kiwi", "Lemon",
    ];

    internal static readonly KeyMap Keys = new KeyMap()
        .On(GalleryKeys.Up,     () => new NavUpMsg())
        .On(GalleryKeys.Down,   () => new NavDownMsg())
        .On(GalleryKeys.Select, () => new NavSelectMsg());

    public (IModel Model, ICmd? Cmd) OnNavUp() => (Select(Math.Max(0, SelectedIndex - 1)), null);

    public (IModel Model, ICmd? Cmd) OnNavDown() => (Select(Math.Min(Items.Length - 1, SelectedIndex + 1)), null);

    public (IModel Model, ICmd? Cmd) OnNavSelect() => SelectedIndex < 0 ? (this, null) : (new ListPageComponent() { SelectedIndex = SelectedIndex, ScrollOffset = ScrollOffset, ViewportHeight = ViewportHeight, LastPicked = Items[SelectedIndex], Result = Items[SelectedIndex] }, null);

    /// <summary>The list was laid out: keep the selection in view at its real height.</summary>
    public (IModel Model, ICmd? Cmd) OnRegionChanged(RegionChangedMsg msg)
    {
        if (msg.FocusKey != ListKey) return (this, null);
        return (new ListPageComponent()
        {
            SelectedIndex = SelectedIndex,
            ScrollOffset = List.ComputeScrollOffset(SelectedIndex, msg.Region.Height, ScrollOffset),
            ViewportHeight = msg.Region.Height,
            LastPicked = LastPicked,
            Result = Result,
        }, null);
    }

    private ListPageComponent Select(int index) => new()
    {
        SelectedIndex = index,
        ScrollOffset = List.ComputeScrollOffset(index, ViewportHeight, ScrollOffset),
        ViewportHeight = ViewportHeight,
        LastPicked = LastPicked,
        Result = Result,
    };

    public IWidget View()
    {
        var pickedText = string.IsNullOrEmpty(LastPicked)
            ? SelectedIndex < 0 ? "Nothing marked yet: press Down" : "Press Enter to select an item"
            : $"Last selected: \"{LastPicked}\"";
        return new Container(Axis.Vertical, [
            new Container(Axis.Vertical, height: SizeConstraint.Fixed(Items.Length + 1), children: [
                new List(Items, SelectedIndex,
                    scrollOffset: ScrollOffset) { HasFocus = true, FocusKey = ListKey }
            ]),
            new Container(Axis.Vertical, height: SizeConstraint.Fixed(1), children: [
                new TextBlock(pickedText),
            ]),
        ]);
    }
}