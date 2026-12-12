# Presenters

A presenter shows navigation state on the navigation surface of a host: the part of the native UI that the presenter alone drives. [The path of one navigation](architecture.md#the-path-of-one-navigation) describes where it comes in, and [Packages](architecture.md#packages) what a presenter package is. This page describes [the presenter](#the-presenter), [what a presenter is given](#what-a-presenter-is-given) and how a presenter reports [what the user changes](#what-the-user-changes) on the surface. The types are in the `AdamE.AppNav.Presentation` namespace.

The [router](router.md) calls a presenter for navigation requests, [Back plans](back.md#run-a-back), [presenter reports](router.md#presenter-reports) and [explicit refreshes](router.md#show-the-current-state).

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

    // This presenter has nothing to report: nobody but the presenter changes its surface.
    public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested
    {
        add { }
        remove { }
    }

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
- **A presenter that can show only some shapes of state refuses a plan of another shape before it changes anything,** by throwing `NotSupportedException`. The example shows a state with no window, as no lines, and a state of one window with one stack and no modal, and refuses every other. A presenter of one window with one stack, and at most one modal over it, can leave the check of a state that has a window to a [topology](topology.md#checking-a-state); what it does for a state with no window stays its own to decide.
- **The token is cancelled when the operation is.** A presenter that stops because of the token puts the surface back as for any failure, and then throws `OperationCanceledException` or returns a task that is cancelled. A presenter need not look at the token. Whether it does or not, the same holds: where its task completes successfully, the surface shows the target state, and where it throws, the surface shows what it showed when the presenter was called.
- **A router goes by the task, not by the token.** The cutoff for a cancellation is the task completing successfully. Until then a presenter can still stop because of the token, also where the surface already shows the target state while the presenter waits for something more, such as the end of a native transition: it puts the surface back, and throws. Once the task has completed successfully, the router commits the target state, also where the token was cancelled in the meantime. So at that commit the state that is committed is the state the surface shows. The surface can differ from it again later, by a change of the user or because the host recreates what it shows.
- **A presenter changes the navigation surface only while it carries out a plan.** What the user changes on the surface directly, as by a swipe back, is the user's change, not the presenter's, and the presenter [reports it](#what-the-user-changes).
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
- **A reconciliation that the surface does not show is refused.** The presenter throws, and does not change the surface to make it so: the surface is left as the user left it. So is one that is not for the presenter's last report, as [Reporting a change](#reporting-a-change) describes. The example throws `InvalidOperationException`; the contract names no type.
- **A refresh shows everything again,** also what the surface seems to show already. The host can have recreated what it shows, so a native artifact that the presenter still holds for an entry can be one that is no longer on the surface. A presenter that otherwise changes only what its surface lacks therefore makes every artifact of the target state anew for a refresh. The example writes its whole surface for every plan, so it needs no case for a refresh.

## What a presenter is given

A `NavigationPresentationContext` is what a presenter is given with a plan. The code that carries out an operation makes it, and a test makes one to call a presenter, as the example above does.

| Part | What it is |
| --- | --- |
| `Leases` | access to [route-entry leases](route-entry-leases.md) for the target during this call, or `null` for a context made with either public constructor |
| `CurrentState` | the committed [state](navigation-state.md#the-state): the state the app is in until the plan has been carried out |
| `OperationId` | the id of the operation, which ties together what is recorded of it, such as diagnostics. It is no part of what is shown |
| `Reconciliation` | the [reconciliation](#the-reconciliation) the plan carries out, for a plan of the kind `Reconcile` that was made from one; `null` for a plan of another kind |

- **The current state is the state the router last committed.** It is not always a state the presenter drew. The state a router starts with is committed without a presenter having shown it, so the current state of the first plan can be one that the surface has never shown, with windows and entries in it. A state that was committed by a reconciliation is one the user made on the surface, which the presenter only took over.
- **The surface need not show the current state.** Besides the start, the user can have changed the surface since the state was committed, and the host can have recreated what it shows. So a presenter works out a change from what its surface shows, as the example does, and never from the current state alone: a presenter that took the current state for what is on the surface would leave out what is not there. It reads the current state for what the router takes the app to be in.
- **For a `Reconcile` the current state is the state the user's change was reported from.** The surface shows the target state of the plan in its place.
- **For a `Refresh` the current state equals the target state of the plan,** and the surface can show less than it, or nothing: a host that has made its native artifacts anew, with an empty stack, asks for a refresh to have them filled.
- **The current state can be `NavigationState.Empty`,** whose `ActiveWindow` is `null`, as where a router starts with no window.
- **A context has no request.** A presenter shows the target state of a plan however the operation was asked for.
- **For a `Reconcile` the context has the reconciliation the plan carries out,** the same one a presenter reported. It says which report the plan is for, which the target state of the plan cannot always say. A context does not hold the plan, and so cannot check the two against each other: the code that makes a context keeps this rule.
- `new NavigationPresentationContext(currentState, operationId)` has no reconciliation, and `new NavigationPresentationContext(currentState, operationId, reconciliation)` accepts an optional reconciliation. A `null` state or operation id throws `ArgumentNullException` whose `ParamName` is `currentState` or `operationId`. The operation id is any text that is not empty and not only white space, of any length, kept exactly as given, with any leading or trailing white space; a blank one throws `ArgumentException` whose `ParamName` is `operationId`. The constructor checks the state, the operation id and the reconciliation in that order.
- **A reconciliation must start from the exact current state.** The constructor checks that a supplied reconciliation's `BaseState` is the same instance as `currentState`. A different instance, even one equal to `currentState`, throws `ArgumentException` whose `ParamName` is `reconciliation`.
- A context is compared by reference: two contexts made from the same parts are different contexts. Its `ToString` prints only its full type name, and the exceptions its constructor raises contain no part of the context.
- A context is a class, not a record, so there is no `with` expression to copy it. It is immutable and safe to share across threads as far as its state is.

## What the user changes

A user can change the navigation surface directly, as by a swipe back, by dismissing a sheet or by tapping a tab. The surface then shows a state the router has not committed. A presenter reports it with a `NavigationReconciliation`, by raising its `ReconciliationRequested` event, so that the router can take that state as the state the app is in.

This presenter is a list of lines again, with a user who can swipe the top line away.

```csharp
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

var presenter = new LinesPresenter();
var item = new NavigationState(
[
    new WindowNode(
        "main",
        new StackNode(
            "root",
            [new RouteEntry("home", new PageRoute("home")), new RouteEntry("item-42", new PageRoute("item-42"))])),
]);
await presenter.ApplyAsync(new NavigationPlan(item), new NavigationPresentationContext(NavigationState.Empty, "op-1"));

// A router listens to its presenter. Its handler takes note of the reconciliation, and returns.
NavigationReconciliation? reported = null;
presenter.ReconciliationRequested += (_, arguments) => reported = arguments.Reconciliation;

presenter.UserSwipesBack();
Console.WriteLine(string.Join(", ", presenter.Lines));               // home
Console.WriteLine(ReferenceEquals(reported!.BaseState, item));       // True
Console.WriteLine(reported.Source);                                  // HostBack
Console.WriteLine(((StackNode)reported.TargetState.ActiveWindow!.Root!).Top.Id);   // home

// When its turn comes, the router gives the reconciliation back as a plan, with a context that has it. The presenter
// makes sure that it is its last report and that the surface shows the state, and changes nothing.
await presenter.ApplyAsync(
    new NavigationPlan(reported.TargetState, NavigationPlanKind.Reconcile, contextualFallback: false, reported.Reason),
    new NavigationPresentationContext(reported.BaseState, "op-2", reported));
Console.WriteLine(string.Join(", ", presenter.Lines));               // home

public sealed class LinesPresenter : INavigationPresenter
{
    private readonly List<string> _lines = [];

    // The state a change of the user is reported from: the target state of the last plan that was carried out.
    private NavigationState? _carriedOut;

    // The last report since then. A reconciliation that comes back is taken only where it is that report.
    private NavigationReconciliation? _lastReported;

    public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested;

    public IReadOnlyList<string> Lines => _lines;

    // What the user does on the surface. This host does not let the user swipe the last line away.
    public void UserSwipesBack()
    {
        if (_lines.Count < 2)
            return;

        _lines.RemoveAt(_lines.Count - 1);

        // The presenter reports the change once the surface shows it, where somebody listens and it has a state to
        // report from.
        if (ReconciliationRequested is not { } handler || _carriedOut is not { ActiveWindow: { } window } before)
            return;

        // The whole state the surface now shows: the entries of the state it reports from that still have a line.
        var stack = (StackNode)window.Root!;
        NavigationState after = before.WithWindow(
            window.WithRoot(stack.WithEntries(stack.Entries.Take(_lines.Count))));
        _lastReported = new NavigationReconciliation(before, after, NavigationReconciliationSource.HostBack);
        NavigationReconciliationRequestedEventArgs.Raise(this, handler, _lastReported);
    }

    public ValueTask ApplyAsync(
        NavigationPlan plan,
        NavigationPresentationContext context,
        CancellationToken cancellationToken = default)
    {
        NavigationState target = plan.TargetState;
        if (target.Windows.Count != 1 || target.ActiveWindow is not { Root: StackNode stack, Modals.Count: 0 })
            throw new NotSupportedException("This presenter shows one stack in one window, with no modal.");

        string[] lines = [.. stack.Entries.Select(entry => entry.Id)];
        if (plan.Kind is NavigationPlanKind.Reconcile)
        {
            if (!_lines.SequenceEqual(lines))
                throw new InvalidOperationException("The surface does not show the state to reconcile.");

            if (_lastReported is not null && !ReferenceEquals(context.Reconciliation, _lastReported))
                throw new InvalidOperationException("The reconciliation is not the last that was reported.");
        }
        else
        {
            _lines.Clear();
            _lines.AddRange(lines);
        }

        _carriedOut = target;
        _lastReported = null;
        return ValueTask.CompletedTask;
    }
}

public sealed record PageRoute(string Name) : AppRoute;
```

### Reporting a change

- **A presenter raises `ReconciliationRequested` once the surface shows the user's change.** Call `NavigationReconciliationRequestedEventArgs.Raise(this, ReconciliationRequested, reconciliation)` once with the whole event delegate. Each call gives all subscribers the same fresh arguments, with the presenter as sender and the reconciliation itself in the arguments.
- **A presenter reports a change of the user only,** never what it changed itself while it carried out a plan.
- **A presenter raises its reports one at a time, in the order of the changes,** from whichever thread it works on.
- **A handler takes note of the reconciliation and returns.** The router reserves a turn in its handler. It can start reconciling on another thread as soon as the synchronous invocation of the whole delegate ends, even before `Raise` returns. Work after an asynchronous handler yields falls outside that guarantee. Never wait synchronously for work on the router in a handler. That work may be waiting for the handler to return.
- **A subscriber exception propagates to the presenter.** Later subscribers are skipped. A router that already received the report can still act on it. The router's own handler does not throw for a reconciliation the router cannot carry out.
- **A router that takes a reconciliation gives it back as a plan of the kind `Reconcile`,** whose target state is the one that was reported and whose reason is the reconciliation's, with a context that has the reconciliation itself, the same one. The presenter [makes sure that the surface shows it](#what-a-presenter-does-for-each-kind-of-plan), and changes nothing. The plan's target state is then the state the next change is reported from.
- **A router gives the reconciliations of its presenter back in the order in which they were raised,** and gives none back that was raised before one it has already given back. So once the plan of a report has come, the plan of an earlier report does not come any more. A presenter relies on that: after it has carried out the plan of its last report it has no report outstanding, and could not tell a late plan for an earlier report, with a target state the surface shows, from a reconciliation it did not report.
- **A presenter is not told of a reconciliation that a router does not take.** The surface goes on showing what the user made it show, and the presenter still reports from the last plan it carried out. The next plan that comes, of whatever kind, is carried out from what the surface shows, as every plan is.
- **A later report makes an earlier one out of date.** Where the user changes the surface again before the plan of an earlier report has come, the presenter reports again, from the same state, with the whole state the surface now shows.
- **A presenter that has reported takes a `Reconcile` plan only for its last report.** It knows that plan by the reconciliation its context has, which is the report itself, the same one. The presenter refuses the plan of an earlier report by throwing, as it refuses [a reconciliation the surface does not show](#what-a-presenter-does-for-each-kind-of-plan). That holds also where the surface shows the target state of the earlier report again, as after the user has chosen a tab, gone back, and chosen it once more.
- **A presenter tells two reports by the reconciliation, not by the target state.** Two reports can have the same target state, the same instance: a copy method can return the state it was called on where nothing changes, as `WithActiveWindow` does for the window that is active, and `NavigationState.Empty` is one state. Two reconciliations are never the same one.
- **A `Reconcile` plan can come for a reconciliation the presenter did not report,** or with a context that has none. A presenter that has reported nothing since the last plan it carried out checks such a plan against the surface alone. One that has reported refuses it, since it is not for its last report.
- **A presenter raises no report while it carries out a plan.** In that time the surface is the presenter's. It keeps what the user does from taking effect on the surface until the plan is done, as a host that takes no input during a transition does. Where it cannot, and a change of the user takes effect while a plan is carried out, the surface can no longer be taken to show the target state: the plan fails as for any other reason. The presenter puts the surface back to what it showed when it was called, which undoes the user's change as well, and throws.
- **With nobody listening, a presenter has nobody to report to.** It raises nothing, and the surface goes on showing what the user made it show. The next report gives the whole state the surface shows then, with the change that was not reported.
- **A presenter that has not carried out a plan has no state to report from,** and reports nothing.

[Other operations](architecture.md#other-operations) describes what a router does with a reconciliation: it rejects one that comes too late, and takes waiting reconciliations before other operations. The [router](router.md#presenter-reports) silently drops a waiting report when a newer one arrives before its turn starts.

### The reconciliation

| Part | What it is |
| --- | --- |
| `BaseState` | the state the change is reported from: the target state of the last plan the presenter carried out |
| `TargetState` | the whole state the surface now shows |
| `Source` | what the user did |
| `Reason` | a short text for diagnostics that says what happened, or `null` |

- **The base state is the target state of the last plan the presenter carried out,** of whatever kind: a navigation, a Back, a refresh, or a reconciliation that came back as a plan. The target state of a reconciliation is not a state to report from until then.
- **A presenter gives the base state itself, the same state,** and not a state it made anew to equal it. It is how a router tells whether the reconciliation is still about the state the app is in, or comes too late. The example keeps that state for this purpose alone: it never shows it again in place of the state of a plan.
- **The target state is the whole state the surface shows,** with everything the user has changed since the base state, whether the presenter reported it before or not. A presenter makes it from the base state, with the methods that [make a changed copy](navigation-state.md#making-a-changed-copy), keeping what the user did not change. The entries that are still shown then keep their ids, and are the same entries.
- **The two states can be equal, and either can be `NavigationState.Empty`.** A reconciliation does not say what a change has to be.
- **The reason follows the rules of [a plan's reason](planning.md#reason).** It is fixed words, with no value of a route, of metadata or of a link, and it becomes the reason of the plan that carries the reconciliation out. One that is empty or only white space throws `ArgumentException` whose `ParamName` is `reason`; a reason is otherwise kept exactly as given.
- `new NavigationReconciliation(baseState, targetState, source)` has no reason, and `new NavigationReconciliation(baseState, targetState, source, reason)` gives every part. A `null` state throws `ArgumentNullException` whose `ParamName` is `baseState` or `targetState`, and a source that is not a value of `NavigationReconciliationSource` throws `ArgumentOutOfRangeException` whose `ParamName` is `source`. The arguments are checked in order: the base state, the target state, the source, the reason.
- A reconciliation is compared by reference: two reconciliations made from the same parts are different reconciliations. Its `ToString` prints only its full type name, and the messages of the exceptions its constructors raise contain neither the reason nor any part of a state; the one for a source that is not a source gives the number that was passed.
- A reconciliation is a class, not a record, so there is no `with` expression to copy it. It is immutable and safe to share across threads as far as its states are.
- `NavigationReconciliationRequestedEventArgs.Raise(sender, handler, reconciliation)` accepts a `null` handler when nobody listens. It still checks `sender` and `reconciliation` in order. A `null` value throws `ArgumentNullException` with the corresponding parameter name.

### Sources

A `NavigationReconciliationSource` says what the user did. It is for what is recorded of a reconciliation, such as diagnostics, and does not change what the reconciliation leads to.

| Source | The user |
| --- | --- |
| `Unknown` | did something the presenter does not name, or none of the others. It is the default value |
| `HostBack` | went back by a gesture or a control of the host, such as a swipe back or a system Back button, and the surface already shows where that led |
| `ModalDismissed` | dismissed a modal, as by swiping a sheet down |
| `BranchChanged` | chose another branch of a branch host, as by tapping a tab |

- **`HostBack` here is a Back the surface has already carried out.** The presenter reports where it led, and the router takes that state over with a plan of the kind `Reconcile`: no back navigator plans it. A Back that the host asks the router for, before anything has changed on the surface, is planned by a back navigator and carried out with a plan of the kind `Back`. The [request source](requests.md#sources) `HostBack` belongs to that second case, and is another value of another type.
- The numbers of these values, from `Unknown` 0 to `BranchChanged` 3, are fixed once released; code that stores a source should store its name.
