using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Gallery;

/// <summary>A fake file system answered a request for the children of a directory.</summary>
sealed record DirectoryListedMsg(string Id, IReadOnlyList<TreeNode> Children) : IMsg;

/// <summary>
/// Tree page component: a file system that does not exist, listed lazily. Opening a folder asks
/// <see cref="FakeDisk"/> for its entries through a <see cref="Cmd"/> that takes a moment, which
/// is what a database or a remote server would take; the "loading…" row shows meanwhile.
/// </summary>
sealed record TreePageComponent(
    IReadOnlyList<TreeNode> Roots,
    TreeState Nav,
    string Note = "") : IComponent
{
    internal const string TreeKey = "gallery-tree";

    /// <summary>The root folder, already listed one level deep, and the first folder open.</summary>
    public static TreePageComponent Initial { get; } = Create();

    private static TreePageComponent Create()
    {
        IReadOnlyList<TreeNode> roots = [FakeDisk.Folder("/home/demo", "demo"), FakeDisk.Folder("/etc", "etc"), FakeDisk.Folder("/var", "var")];
        roots = TreeNode.WithChildren(roots, "/home/demo", FakeDisk.List("/home/demo"));
        return new(roots, new TreeState(["/home/demo"], "/home/demo"));
    }

    public ICmd? Init() => null;

    public Step Update(IMsg msg)
    {
        switch (msg)
        {
            // Laid out: the rows the tree really shows.
            case RegionChangedMsg { FocusKey: TreeKey } region:
                return (this with { Nav = Nav.WithViewport(region.Region.Height, Roots) }, null);

            case KeyMsg key:
                {
                    var (nav, load) = Nav.HandleKey(key, Roots);
                    if (ReferenceEquals(nav, Nav)) return (this, null);
                    return (this with { Nav = nav, Note = "" },
                        load is null ? null : List(load));
                }

            case DirectoryListedMsg listed:
                {
                    var roots = TreeNode.WithChildren(Roots, listed.Id, listed.Children);
                    return (this with { Roots = roots, Nav = Nav.Loaded(listed.Id, roots), Note = $"Listed {listed.Id}: {listed.Children.Count} entries" }, null);
                }
        }
        return (this, null);
    }

    // A listing that takes a moment, as a server would.
    private static ICmd List(string id) => Cmd.Run(async ct =>
    {
        await Task.Delay(FakeDisk.Latency, ct);
        return new DirectoryListedMsg(id, FakeDisk.List(id));
    });

    /// <summary>The line under the tree.</summary>
    public string Status =>
        Note.Length > 0 ? Note
        : Nav.SelectedNode(Roots) is { } n ? $"{n.Id}{(n.HasChildren ? "  ·  folder" : "")}" : "Nothing selected";

    public IWidget View() => new Container(Axis.Vertical,
    [
        new Tree(Roots, Nav) { HasFocus = true, FocusKey = TreeKey },
        new Container(Axis.Vertical, height: SizeConstraint.Fixed(1), children: [new TextBlock(Status)]),
    ]);
}

/// <summary>A deterministic, endless file system: what a folder holds follows from its path.</summary>
static class FakeDisk
{
    public static readonly TimeSpan Latency = TimeSpan.FromMilliseconds(600);

    private static readonly string[] Folders = ["src", "docs", "assets", "tests", "build", "notes"];
    private static readonly string[] Files = ["readme.md", "main.cs", "config.json", "todo.txt", "logo.png", "data.csv", "app.log"];

    public static TreeNode Folder(string path, string name) =>
        new(path, name) { Icon = "▪", HasChildren = true, Style = Style.Default.Foreground(Color.Cyan) };

    /// <summary>The entries of <paramref name="path"/>: folders first, then files with a size as detail.</summary>
    public static IReadOnlyList<TreeNode> List(string path)
    {
        int depth = path.Count(c => c == '/');
        int seed = path.Aggregate(17, (h, c) => unchecked(h * 31 + c));
        var rng = new Random(seed);

        var folders = depth >= 4 ? 0 : rng.Next(0, 4);
        var files = rng.Next(1, 6);
        var entries = new List<TreeNode>();
        foreach (var name in Folders.OrderBy(_ => rng.Next()).Take(folders).OrderBy(n => n, StringComparer.Ordinal))
            entries.Add(Folder($"{path}/{name}", name));
        foreach (var name in Files.OrderBy(_ => rng.Next()).Take(files).OrderBy(n => n, StringComparer.Ordinal))
            entries.Add(new TreeNode($"{path}/{name}", name) { Icon = "·", Detail = $"{rng.Next(1, 900)} KB" });
        return entries;
    }
}
