// A pretend build drawn inline: a few rows under the prompt instead of the whole screen.
// Each finished step is printed above the live rows with Cmd.Println and stays in the
// terminal's scrollback; the spinner and progress bar stay under them until the build ends,
// and the last frame is left behind as the build's summary.
//
//   dotnet run --project samples/ConsoleForge.InlineBuild
//
// Q or Ctrl+C stops early.

using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

await App.Run(new BuildModel(), viewport: Viewport.Inline());

sealed record TickMsg : IMsg;

sealed record BuildModel(int Step = 0, int Tick = 0, bool Done = false) : IModel, IHasSubscriptions
{
    private static readonly string[] Steps =
    [
        "restore packages", "compile ConsoleForge", "compile ConsoleForge.SourceGen",
        "run source generator", "compile tests", "run 1389 tests", "pack nupkgs",
    ];

    // A step takes this many ticks of 80 ms.
    private const int TicksPerStep = 12;

    private static readonly Style Green = Style.Default.Foreground(Color.Green).Bold();
    private static readonly Style Dim = Style.Default.Faint();

    public ICmd? Init() => Cmd.Println(StyledText.Of(new StyledSpan("Building", Style.Default.Bold()), " 7 steps"));

    public (IModel Model, ICmd? Cmd) Update(IMsg msg)
    {
        switch (msg)
        {
            case KeyMsg { Key: ConsoleKey.Q }:
            case KeyMsg { Key: ConsoleKey.C, Ctrl: true }:
                return (this, Cmd.Sequence(Cmd.Println(StyledText.Of(new StyledSpan("stopped", Dim))), Cmd.Quit()));

            case TickMsg when !Done:
                if (Tick + 1 < TicksPerStep) return (this with { Tick = Tick + 1 }, null);

                var finished = Cmd.Println(StyledText.Of(new StyledSpan("✓", Green), $" {Steps[Step]}",
                    new StyledSpan($"  {TicksPerStep * 80} ms", Dim)));
                if (Step + 1 < Steps.Length) return (this with { Step = Step + 1, Tick = 0 }, finished);

                return (this with { Step = Steps.Length, Tick = 0, Done = true }, Cmd.Sequence(finished, Cmd.Quit()));

            default:
                return (this, null);
        }
    }

    public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
        Done ? [] : [("tick", Sub.Interval(TimeSpan.FromMilliseconds(80), _ => new TickMsg()))];

    public IWidget View() => new Container(Axis.Vertical,
    [
        Done
            ? new TextBlock(StyledText.Of(new StyledSpan("Build succeeded", Green))) { Height = SizeConstraint.Fixed(1) }
            : new Spinner(Tick, $"{Steps[Step]}…") { Height = SizeConstraint.Fixed(1) },
        new ProgressBar(Step * TicksPerStep + Tick, Steps.Length * TicksPerStep) { Height = SizeConstraint.Fixed(1) },
    ]);
}
