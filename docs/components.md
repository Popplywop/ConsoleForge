# Components

When a model grows, split it into pages. An `IComponent` is a model of its own, with its own state, keys and view, that lives inside another.

## A page

<!-- doccheck: snippet -->
```csharp
sealed record IncrMsg : IMsg;

sealed record CounterPage(int Count = 0) : Model, IComponent
{
    static readonly KeyMap Keys = new KeyMap()
        .On(ConsoleKey.UpArrow, () => new IncrMsg());

    public override Step Update(IMsg msg)
    {
        if (Keys.Handle(msg) is { } action) msg = action;
        return msg is IncrMsg ? this with { Count = Count + 1 } : this;
    }

    public override IWidget View() => new TextBlock($"Count: {Count}");
}

// The parent passes messages down and stores what comes back.
sealed record AppModel(CounterPage Counter) : IModel
{
    public Step Update(IMsg msg)
    {
        var (next, cmd) = Component.Delegate(Counter, msg);
        return (this with { Counter = next! }, cmd);
    }

    public IWidget View() => Counter.View();
}
```

## A dialog that returns something

`IComponent<T>` has a `Result`. The parent checks `IsCompleted()` and drops the component when it is done:

```csharp
sealed record FilePicker(string? Result = null) : IComponent<string>
{
    string IComponent<string>.Result => Result!;
    // Update sets Result when the user picks a file
}

// In the parent's Update:
var (next, cmd) = Component.Delegate(Picker, msg);
if (next.IsCompleted())
    return (this with { Picker = null, ChosenFile = next.Result }, cmd);
```

## Timers in a page

Only the root model is asked for subscriptions. It includes its pages' with `Component.Subscriptions`. See [Subscriptions of nested components](commands-and-subscriptions.md#subscriptions-of-nested-components).

## Less typing

The [source generator](../src/ConsoleForge.SourceGen/README.md) writes the `Update` switch from methods named after your messages.
