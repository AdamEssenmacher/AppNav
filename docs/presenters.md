# Presenters

A presenter shows navigation state on the navigation surface of a host: the part of the native UI that the presenter alone drives. [The path of one navigation](architecture.md#the-path-of-one-navigation) describes where it comes in, and [Packages](architecture.md#packages) what a presenter package is. This page describes [the presenter](#the-presenter) and [what a presenter is given](#what-a-presenter-is-given). The types are in the `AdamE.AppNav.Presentation` namespace.

The library is not finished here. The router, which calls a presenter, is not built yet: what this page says a router does is what a presenter will be able to rely on from it. How a presenter reports what the user changed on the surface directly, and the topology that a presenter of a fixed shape checks a plan against, are not built yet either.

## The presenter

An `INavigationPresenter` is written for one UI technology. A router gives it the [plan](planning.md#the-plan) of every operation, and takes the operation as carried out only once the task of `ApplyAsync` has completed successfully.

This presenter is for an app of one window with one stack. Its navigation surface is a list of lines, one for each route entry.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

var presenter = new LinesPresenter();
NavigationState home = Stack("home");
NavigationState item = Stack("home", "item-42");

// A navigation: the presenter changes the surface until it shows the target state.
await presenter.ApplyAsync(new NavigationPlan(home), new NavigationPresentationContext(NavigationState.Empty, "op-1"));
await presenter.ApplyAsync(new NavigationPlan(item), new NavigationPresentationContext(home, "op-2"));
Console.WriteLine(string.Join(", ", presenter.Lines));   // home, item-42

// A Back is carried out in the same way, from a plan of its own kind.
await presenter.ApplyAsync(
    new NavigationPlan(home, NavigationPlanKind.Back, contextualFallback: false, reason: null),
    new NavigationPresentationContext(item, "op-3"));
Console.WriteLine(string.Join(", ", presenter.Lines));   // home

// A shape this presenter cannot show is refused before anything changes.
var tabs = new NavigationState(
[
    new WindowNode(
        "main",
        new BranchHostNode(
            "tabs", [new NavigationBranch("one", new StackNode("one", [Entry("feed")]))], "one")),
]);
try
{
    await presenter.ApplyAsync(new NavigationPlan(tabs), new NavigationPresentationContext(home, "op-4"));
}
catch (NotSupportedException exception)
{
    Console.WriteLine(exception.Message);   // This presenter shows one stack in one window, with no modal.
}

Console.WriteLine(string.Join(", ", presenter.Lines));   // home

static NavigationState Stack(params string[] ids) =>
    new([new WindowNode("main", new StackNode("root", ids.Select(Entry)))]);

static RouteEntry Entry(string id) => new(id, new PageRoute(id));

public sealed class LinesPresenter : INavigationPresenter
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines => _lines;

    public ValueTask ApplyAsync(
        NavigationPlan plan,
        NavigationPresentationContext context,
        CancellationToken cancellationToken = default)
    {
        // Everything that can fail is done before the surface is touched, so there is nothing to put back.
        NavigationState target = plan.TargetState;
        string[] lines = [];
        if (target.Windows.Count > 0)
        {
            if (target.Windows.Count != 1 || target.ActiveWindow is not { Root: StackNode stack, Modals.Count: 0 })
                throw new NotSupportedException("This presenter shows one stack in one window, with no modal.");

            lines = [.. stack.Entries.Select(entry => entry.Id)];
        }

        cancellationToken.ThrowIfCancellationRequested();

        // For a reconciliation the surface shows the target state already, since the user changed it: the presenter
        // makes sure that it does, and changes nothing.
        if (plan.Kind is NavigationPlanKind.Reconcile)
        {
            if (!_lines.SequenceEqual(lines))
                throw new InvalidOperationException("The surface does not show the state to reconcile.");

            return ValueTask.CompletedTask;
        }

        // A list can be written whole, which is also what a refresh asks for.
        _lines.Clear();
        _lines.AddRange(lines);
        return ValueTask.CompletedTask;
    }
}

public sealed record PageRoute(string Name) : AppRoute;
```

- **A presenter carries out a plan so that the navigation surface shows the target state of the plan,** the whole of it. The task of `ApplyAsync` completes successfully only then. A router takes the operation as carried out when the task has completed successfully, so a presenter whose task does so early leaves the app in a state it does not show. A task that carries an exception, or is cancelled, is complete as well, and is a failure.
- **A plan holds a state, not the steps to reach it.** A presenter works out what has to change from what its surface shows and the target state of the plan. A real presenter changes only what differs, where the example, whose surface is a list, writes all of it again.
- **A presenter maps route entries to its own native artifacts.** The id of an entry says which occurrence of a route it is, so an entry that the surface shows and that the target state has, under the same id, is the same occurrence, and can keep its artifact. That is asked of what the surface shows, not of the current state, which can have an entry whose artifact is no longer there. What the entry holds can still differ: a planner can give an entry another route or other metadata under the id it had. A presenter brings the artifact up to what the entry now holds, and makes a new one where the artifact it has cannot show the new route, as where the route is of another type.
- **A presenter supplies what the state does not hold.** The state has no titles, icons or badges, because they can change while the app stays where it is. What a branch host shows for each of its branches, such as the label of a tab, a presenter finds from the id of the host and the id of the branch.
- **A presenter that cannot carry out a plan throws.** Its task does not complete successfully with the surface showing something else. Before it throws, it puts the surface back to what it showed when it was called, as far as it had changed it. An exception a presenter throws fails the operation, whatever its type, and the committed state does not change. It makes no difference whether the exception is thrown by the call or carried by the task it returns, which is awaited once.
- **A presenter that can show only some shapes of state refuses a plan of another shape before it changes anything,** by throwing `NotSupportedException`. The example shows a state with no window, as no lines, and a state of one window with one stack and no modal, and refuses every other.
- **The token is cancelled when the operation is.** A presenter that stops because of the token puts the surface back as for any failure, and then throws `OperationCanceledException` or returns a task that is cancelled. A presenter need not look at the token. Whether it does or not, the same holds: where its task completes successfully, the surface shows the target state, and where it throws, the surface shows what it showed when the presenter was called.
- **A router goes by the task, not by the token.** The cutoff for a cancellation is the task completing successfully. Until then a presenter can still stop because of the token, also where the surface already shows the target state while the presenter waits for something more, such as the end of a native transition: it puts the surface back, and throws. Once the task has completed successfully, the router commits the target state, also where the token was cancelled in the meantime. So at that commit the state that is committed is the state the surface shows. The surface can differ from it again later, by a change of the user or because the host recreates what it shows.
- **A presenter changes the navigation surface only while it carries out a plan.** What the user changes on the surface directly, as by a swipe back, is the user's change, not the presenter's.
- **A presenter does not take what it shows for the committed state.** That state is the router's, and is given with each plan. A presenter always shows the target state of the plan it is given, for a refresh as for any other plan, and never a state it kept from an earlier plan: a state it kept can be one that was never committed, as the target of a plan that failed.
- **A presenter does not share its navigation surface with another router.**
- **A router gives its presenter one plan at a time,** and does not give it the next until the task of the last is complete, however it ended. It never gives a plan or a context that is `null`. The call can come from any thread: a presenter whose native artifacts belong to one thread takes the work there itself. A presenter must not start another operation on the router that called it and wait for it: operations run one at a time, so the two would wait for each other forever.

### What a presenter does for each kind of plan

Every operation that changes or reapplies the state is carried out from a plan, and the [kind](planning.md#kinds) of the plan says what the presenter is to do.

| Kind | What the presenter does |
| --- | --- |
| `Navigate` | changes the surface until it shows the target state |
| `Back` | changes the surface until it shows the target state, as for a navigation |
| `Reconcile` | makes sure that the surface shows the target state, which the user's own change led to, and takes it as what it shows, without changing the surface |
| `Refresh` | shows the target state anew, all of it, as after the host has recreated what it shows. The target state equals the current state |

- **The target state of a `Navigate` or a `Back` can be the state the surface shows already.** There is then nothing to change.
- **A target state can have no window,** as `NavigationState.Empty` has none. A presenter that cannot show that refuses it as it refuses any other shape.
- **A reconciliation that the surface does not show is refused.** The presenter throws, and does not change the surface to make it so: the surface is left as the user left it. The example throws `InvalidOperationException`; the contract names no type.
- **A refresh shows everything again,** also what the surface seems to show already. The host can have recreated what it shows, so a native artifact that the presenter still holds for an entry can be one that is no longer on the surface. A presenter that otherwise changes only what its surface lacks therefore makes every artifact of the target state anew for a refresh. The example writes its whole surface for every plan, so it needs no case for a refresh.

## What a presenter is given

A `NavigationPresentationContext` is what a presenter is given with a plan. The code that carries out an operation makes it, and a test makes one to call a presenter, as the example above does.

| Part | What it is |
| --- | --- |
| `CurrentState` | the committed [state](navigation-state.md#the-state): the state the app is in until the plan has been carried out |
| `OperationId` | the id of the operation, which ties together what is recorded of it, such as diagnostics. It is no part of what is shown |

- **The current state is the state the router last committed.** It is not always a state the presenter drew. The state a router starts with is committed without a presenter having shown it, so the current state of the first plan can be one that the surface has never shown, with windows and entries in it. A state that was committed by a reconciliation is one the user made on the surface, which the presenter only took over.
- **The surface need not show the current state.** Besides the start, the user can have changed the surface since the state was committed, and the host can have recreated what it shows. So a presenter works out a change from what its surface shows, as the example does, and never from the current state alone: a presenter that took the current state for what is on the surface would leave out what is not there. It reads the current state for what the router takes the app to be in.
- **For a `Reconcile` the current state is the state the user's change started from,** which the surface no longer shows.
- **For a `Refresh` the current state equals the target state of the plan,** and the surface can show less than it, or nothing: a host that has made its native artifacts anew, with an empty stack, asks for a refresh to have them filled.
- **The current state can be `NavigationState.Empty`,** whose `ActiveWindow` is `null`, as where a router starts with no window.
- **A context has no request.** A presenter shows the target state of a plan however the operation was asked for.
- `new NavigationPresentationContext(currentState, operationId)` gives both parts. A `null` one throws `ArgumentNullException` whose `ParamName` is `currentState` or `operationId`. The operation id is any text that is not empty and not only white space, of any length, kept exactly as given, with any leading or trailing white space; a blank one throws `ArgumentException` whose `ParamName` is `operationId`. The state is checked first.
- A context is compared by reference: two contexts made from the same parts are different contexts. Its `ToString` prints only its full type name, and the exceptions its constructor raises contain no part of the context.
- A context is a class, not a record, so there is no `with` expression to copy it. It is immutable and safe to share across threads as far as its state is.
