using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Presentation;

// The contract of a presenter, shown with a presenter written as an app or a presenter package would write one. Its
// navigation surface is a list of lines, one for each route entry of the one stack it can show, and it changes only
// the lines that differ.
public sealed class NavigationPresenterContractTests
{
    // A presenter changes its surface until it shows the whole target state, changing only what differs.
    [Fact]
    public async Task APresenterShowsTheTargetStateOfANavigation()
    {
        var presenter = new LinesPresenter();
        NavigationState home = Stack("home");

        await Apply(presenter, new NavigationPlan(home), NavigationState.Empty);
        await Apply(presenter, new NavigationPlan(Stack("home", "item-1")), home);

        Assert.Equal(["home", "item-1"], presenter.Lines);
        Assert.Equal(["add home", "add item-1"], presenter.Changes);
    }

    // The task of a presenter completes only once the surface shows the target state: while the presenter is still
    // at work, the task is not complete.
    [Fact]
    public async Task TheTaskOfAPresenterCompletesOnlyOnceTheSurfaceShowsTheTargetState()
    {
        var gate = new TaskCompletionSource();
        var presenter = new LinesPresenter { WaitsBeforeChanging = gate.Task };

        ValueTask task = presenter.ApplyAsync(
            new NavigationPlan(Stack("home")),
            new NavigationPresentationContext(NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);
        bool completeBefore = task.IsCompleted;
        IReadOnlyList<string> linesBefore = [.. presenter.Lines];
        gate.SetResult();
        await task;

        Assert.False(completeBefore);
        Assert.Empty(linesBefore);
        Assert.Equal(["home"], presenter.Lines);
    }

    // A plan can lead to the state the surface shows already: there is then nothing to change.
    [Fact]
    public async Task APlanForTheStateThatIsShownChangesNothing()
    {
        LinesPresenter presenter = await Showing("home");

        await Apply(presenter, new NavigationPlan(Stack("home")), Stack("home"));

        Assert.Empty(presenter.Changes);
        Assert.Equal(["home"], presenter.Lines);
    }

    // A Back is carried out as a navigation is: the surface is changed until it shows the target state.
    [Fact]
    public async Task APresenterShowsTheTargetStateOfABack()
    {
        LinesPresenter presenter = await Showing("home", "item-1");

        await Apply(presenter, Plan(NavigationPlanKind.Back, "home"), Stack("home", "item-1"));

        Assert.Equal(["home"], presenter.Lines);
        Assert.Equal(["remove item-1"], presenter.Changes);
    }

    // A target state can have no window: this presenter shows it as no lines.
    [Fact]
    public async Task ATargetStateWithNoWindowIsShownAsNothing()
    {
        LinesPresenter presenter = await Showing("home", "item-1");

        await Apply(presenter, new NavigationPlan(NavigationState.Empty), Stack("home", "item-1"));

        Assert.Empty(presenter.Lines);
        Assert.Equal(["remove item-1", "remove home"], presenter.Changes);
    }

    // For a reconciliation the surface already shows the target state, since the user changed it directly. The
    // presenter makes sure that it does, and takes it as what it shows, without changing the surface. The current
    // state of the context is the state the change was reported from, which the surface no longer shows.
    [Fact]
    public async Task AReconciliationIsAdoptedWithoutChangingTheSurface()
    {
        LinesPresenter presenter = await Showing("home", "item-1");
        presenter.UserSwipesBack();

        await Apply(presenter, Plan(NavigationPlanKind.Reconcile, "home"), Stack("home", "item-1"));

        Assert.Empty(presenter.Changes);
        Assert.Equal(["home"], presenter.Lines);
    }

    // A reconciliation whose target state the surface does not show cannot be adopted: the presenter throws, and
    // does not change the surface to make it so. The surface is left as the user left it.
    [Fact]
    public async Task AReconciliationThatTheSurfaceDoesNotShowIsRefused()
    {
        LinesPresenter presenter = await Showing("home", "item-1", "item-2");
        presenter.UserSwipesBack();

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await Apply(
                presenter, Plan(NavigationPlanKind.Reconcile, "home"), Stack("home", "item-1", "item-2")));

        Assert.Empty(presenter.Changes);
        Assert.Equal(["home", "item-1"], presenter.Lines);
    }

    // For a refresh the presenter shows the target state anew, all of it, also what its surface seems to show
    // already: the host can have recreated what it shows, so what the presenter holds can be stale.
    [Fact]
    public async Task ARefreshShowsTheCurrentStateAnew()
    {
        LinesPresenter presenter = await Showing("home", "item-1");
        NavigationState current = Stack("home", "item-1");

        await Apply(presenter, new NavigationPlan(current, NavigationPlanKind.Refresh, false, null), current);

        Assert.Equal(["remove item-1", "remove home", "add home", "add item-1"], presenter.Changes);
        Assert.Equal(["home", "item-1"], presenter.Lines);
    }

    // A host can recreate what it shows, with nothing in it, and ask for a refresh. The current state of the context
    // is still the committed one, which the surface no longer shows, and the presenter fills the surface from the
    // target state.
    [Fact]
    public async Task ARefreshFillsASurfaceThatTheHostHasRecreated()
    {
        LinesPresenter presenter = await Showing("home", "item-1");
        NavigationState current = Stack("home", "item-1");
        presenter.HostRecreatesTheSurface();

        await Apply(presenter, new NavigationPlan(current, NavigationPlanKind.Refresh, false, null), current);

        Assert.Equal(["add home", "add item-1"], presenter.Changes);
        Assert.Equal(["home", "item-1"], presenter.Lines);
    }

    // A presenter need not look at the token. One that does not shows the target state although the token is
    // cancelled, and its task completes: the surface then shows the target state, which is what a router goes by.
    [Fact]
    public async Task APresenterThatDoesNotLookAtTheTokenShowsTheTargetState()
    {
        LinesPresenter presenter = await Showing("home");
        presenter.LooksAtTheToken = false;

        ValueTask task = presenter.ApplyAsync(
            new NavigationPlan(Stack("home", "item-1")),
            new NavigationPresentationContext(Stack("home"), "operation-2"),
            new CancellationToken(canceled: true));
        await task;

        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(["home", "item-1"], presenter.Lines);
    }

    // A presenter that can show only some shapes of state refuses a plan of another shape before it changes
    // anything.
    [Fact]
    public async Task APlanOfAShapeThePresenterCannotShowIsRefusedBeforeAnythingChanges()
    {
        LinesPresenter presenter = await Showing("home");
        var tabs = new NavigationState(
        [
            new WindowNode(
                "main",
                new BranchHostNode(
                    "tabs", [new NavigationBranch("one", new StackNode("one", [Entry("home")]))], "one")),
        ]);

        await Assert.ThrowsAsync<NotSupportedException>(
            async () => await Apply(presenter, new NavigationPlan(tabs), Stack("home")));

        Assert.Empty(presenter.Changes);
        Assert.Equal(["home"], presenter.Lines);
    }

    // A presenter that fails part way puts the surface back to what it showed when it was called, the lines it had
    // removed as well as those it had added, before it throws. That holds for a navigation and for a refresh.
    [Theory]
    [InlineData(NavigationPlanKind.Navigate)]
    [InlineData(NavigationPlanKind.Refresh)]
    public async Task APresenterThatFailsPutsTheSurfaceBackBeforeItThrows(NavigationPlanKind kind)
    {
        var failure = new InvalidTimeZoneException("surface");
        LinesPresenter presenter = await Showing("home", "item-1");
        NavigationState current = Stack("home", "item-1");
        NavigationState target = kind is NavigationPlanKind.Refresh ? current : Stack("home", "item-2", "item-3");
        presenter.FailsToAdd = (kind is NavigationPlanKind.Refresh ? "item-1" : "item-3", failure);

        InvalidTimeZoneException exception = await Assert.ThrowsAsync<InvalidTimeZoneException>(
            async () => await Apply(presenter, new NavigationPlan(target, kind, false, null), current));

        Assert.Same(failure, exception);
        Assert.Equal(["home", "item-1"], presenter.Lines);
        Assert.Equal(
            kind is NavigationPlanKind.Refresh
                ? ["remove item-1", "remove home", "add home", "add item-1"]
                : ["remove item-1", "add item-2", "remove item-2", "add item-1"],
            presenter.Changes);
    }

    // The state a router starts with is committed without a presenter having shown it, so the current state of the
    // first plan can be one the surface has never shown. A presenter works from what its surface shows, and so adds
    // everything that is not there.
    [Fact]
    public async Task APresenterShowsWhatItsSurfaceLacksAlthoughTheCurrentStateHasIt()
    {
        var presenter = new LinesPresenter();
        NavigationState initial = Stack("home", "item-1");

        await Apply(presenter, new NavigationPlan(Stack("home", "item-1", "item-2")), initial);

        Assert.Equal(["home", "item-1", "item-2"], presenter.Lines);
        Assert.Equal(["add home", "add item-1", "add item-2"], presenter.Changes);
    }

    // A presenter can fail by throwing from the call itself, before it returns a task, as one whose method is not
    // asynchronous does. Code that calls a presenter has to expect that as well as a task that carries the
    // exception.
    [Fact]
    public void AnExceptionOfAPresenterCanBeThrownByTheCall()
    {
        var failure = new InvalidTimeZoneException("surface");
        INavigationPresenter presenter = new ThrowingPresenter(failure);

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () =>
            {
                _ = presenter.ApplyAsync(
                    new NavigationPlan(Stack("home")),
                    new NavigationPresentationContext(NavigationState.Empty, "operation-1"),
                    TestContext.Current.CancellationToken);
            });

        Assert.Same(failure, exception);
    }

    // A presenter whose method is asynchronous fails by the task it returns: the call returns a task, and awaiting
    // it throws. The surface is put back all the same.
    [Fact]
    public async Task AnExceptionOfAPresenterCanBeCarriedByItsTask()
    {
        var failure = new InvalidTimeZoneException("surface");
        LinesPresenter presenter = await Showing("home");
        presenter.WaitsBeforeChanging = Task.Delay(1, TestContext.Current.CancellationToken);
        presenter.FailsToAdd = ("item-1", failure);

        ValueTask task = presenter.ApplyAsync(
            new NavigationPlan(Stack("home", "item-1")),
            new NavigationPresentationContext(Stack("home"), "operation-2"),
            TestContext.Current.CancellationToken);
        InvalidTimeZoneException exception = await Assert.ThrowsAsync<InvalidTimeZoneException>(
            async () => await task);

        Assert.Same(failure, exception);
        Assert.Equal(["home"], presenter.Lines);
    }

    // A presenter that stops because of the token, part way through its changes, puts the surface back and then
    // throws.
    [Fact]
    public async Task APresenterThatIsCancelledPartWayPutsTheSurfaceBack()
    {
        using var source = new CancellationTokenSource();
        LinesPresenter presenter = await Showing("home", "item-1");
        presenter.AfterEachChange = change =>
        {
            if (change == "add item-2")
                source.Cancel();
        };

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await presenter.ApplyAsync(
                new NavigationPlan(Stack("home", "item-2", "item-3")),
                new NavigationPresentationContext(Stack("home", "item-1"), "operation-2"),
                source.Token));

        Assert.Equal(source.Token, exception.CancellationToken);
        Assert.Equal(["home", "item-1"], presenter.Lines);
        Assert.Equal(["remove item-1", "add item-2", "remove item-2", "add item-1"], presenter.Changes);
    }

    // The cutoff for a cancellation is the task completing, not the surface showing the target state. A presenter
    // that has made every change and still waits, as for a native transition to end, stops where the token is
    // cancelled then: it puts the surface back and throws, and its task does not complete successfully.
    [Fact]
    public async Task APresenterThatIsCancelledAfterItsLastChangePutsTheSurfaceBack()
    {
        using var source = new CancellationTokenSource();
        var gate = new TaskCompletionSource();
        LinesPresenter presenter = await Showing("home", "item-1");
        presenter.WaitsAfterChanging = gate.Task;

        ValueTask task = presenter.ApplyAsync(
            new NavigationPlan(Stack("home", "item-2")),
            new NavigationPresentationContext(Stack("home", "item-1"), "operation-2"),
            source.Token);
        IReadOnlyList<string> shownWhileWaiting = [.. presenter.Lines];
        bool completeWhileWaiting = task.IsCompleted;
        source.Cancel();
        gate.SetResult();
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await task);

        Assert.Equal(["home", "item-2"], shownWhileWaiting);
        Assert.False(completeWhileWaiting);
        Assert.Equal(source.Token, exception.CancellationToken);
        Assert.Equal(["home", "item-1"], presenter.Lines);
        Assert.Equal(["remove item-1", "add item-2", "remove item-2", "add item-1"], presenter.Changes);
    }

    // A presenter that is not cancelled while it waits after its last change completes with the target state shown.
    [Fact]
    public async Task APresenterThatWaitsAfterItsLastChangeCompletesWhereItIsNotCancelled()
    {
        var gate = new TaskCompletionSource();
        LinesPresenter presenter = await Showing("home", "item-1");
        presenter.WaitsAfterChanging = gate.Task;

        ValueTask task = presenter.ApplyAsync(
            new NavigationPlan(Stack("home", "item-2")),
            new NavigationPresentationContext(Stack("home", "item-1"), "operation-2"),
            TestContext.Current.CancellationToken);
        gate.SetResult();
        await task;

        Assert.Equal(["home", "item-2"], presenter.Lines);
    }

    // When the user changes the surface directly, the presenter reports it: it raises the event once the surface
    // shows the change, with the state the change is reported from, the same state the last plan gave it, and the state
    // the surface now shows, made from that one so that the entries that are still shown keep their ids. Carrying out
    // the reconciliation that comes back changes nothing on the surface.
    [Fact]
    public async Task APresenterReportsWhatTheUserChanged()
    {
        var presenter = new LinesPresenter();
        NavigationState shown = Stack("home", "item-1");
        await Apply(presenter, new NavigationPlan(shown), NavigationState.Empty);
        presenter.Changes.Clear();
        var raised = new List<(object? Sender, NavigationReconciliation Reconciliation, string[] Lines)>();
        presenter.ReconciliationRequested +=
            (sender, arguments) => raised.Add((sender, arguments.Reconciliation, [.. presenter.Lines]));

        presenter.UserSwipesBack();

        (object? sender, NavigationReconciliation reconciliation, string[] lines) = Assert.Single(raised);
        Assert.Same(presenter, sender);
        Assert.Equal(["home"], lines);
        Assert.Same(shown, reconciliation.BaseState);
        Assert.Equal(Stack("home"), reconciliation.TargetState);
        Assert.Same(
            ((StackNode)shown.ActiveWindow!.Root!).Entries[0],
            ((StackNode)reconciliation.TargetState.ActiveWindow!.Root!).Entries[0]);
        Assert.Equal(NavigationReconciliationSource.HostBack, reconciliation.Source);

        await Reconcile(presenter, reconciliation);

        Assert.Empty(presenter.Changes);
        Assert.Equal(["home"], presenter.Lines);
    }

    // After a reconciliation has been carried out, its target state is the state the next change of the user is
    // reported from.
    [Fact]
    public async Task TheStateOfAReconciliationThatWasCarriedOutIsTheBaseOfTheNext()
    {
        var presenter = new LinesPresenter();
        await Apply(presenter, new NavigationPlan(Stack("home", "item-1", "item-2")), NavigationState.Empty);
        var raised = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (_, arguments) => raised.Add(arguments.Reconciliation);

        presenter.UserSwipesBack();
        await Reconcile(presenter, raised[0]);
        presenter.UserSwipesBack();

        Assert.Equal(2, raised.Count);
        Assert.Same(raised[0].TargetState, raised[1].BaseState);
        Assert.Equal(Stack("home"), raised[1].TargetState);
    }

    // A later report makes an earlier one out of date. Where the user changes the surface again before the plan of
    // the first report has come, the presenter reports again from the same state, with the whole state the surface
    // now shows. The plan of the first report is then one the surface does not show, and is refused; the plan of
    // the second is carried out.
    [Fact]
    public async Task ALaterReportMakesAnEarlierOneOutOfDate()
    {
        var presenter = new LinesPresenter();
        NavigationState shown = Stack("home", "item-1", "item-2");
        await Apply(presenter, new NavigationPlan(shown), NavigationState.Empty);
        presenter.Changes.Clear();
        var raised = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (_, arguments) => raised.Add(arguments.Reconciliation);

        presenter.UserSwipesBack();
        presenter.UserSwipesBack();

        Assert.Equal(2, raised.Count);
        Assert.Same(shown, raised[0].BaseState);
        Assert.Same(shown, raised[1].BaseState);
        Assert.Equal(Stack("home", "item-1"), raised[0].TargetState);
        Assert.Equal(Stack("home"), raised[1].TargetState);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Reconcile(presenter, raised[0]));
        await Reconcile(presenter, raised[1]);
        Assert.Empty(presenter.Changes);
        Assert.Equal(["home"], presenter.Lines);
    }

    // While a presenter carries out a plan the surface is the presenter's. A change of the user that takes effect in
    // that time, here while the presenter waits for a transition to end, is not reported: the plan fails, and the
    // surface is put back to what it showed when the presenter was called, which undoes the user's change as well.
    [Fact]
    public async Task AChangeOfTheUserWhileAPlanIsCarriedOutFailsThePlan()
    {
        var gate = new TaskCompletionSource();
        var presenter = new LinesPresenter();
        NavigationState before = Stack("home", "old");
        await Apply(presenter, new NavigationPlan(before), NavigationState.Empty);
        var raised = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (_, arguments) => raised.Add(arguments.Reconciliation);
        presenter.WaitsAfterChanging = gate.Task;

        ValueTask task = Apply(presenter, new NavigationPlan(Stack("settings", "details", "edit")), before);
        IReadOnlyList<string> shownWhileWaiting = [.. presenter.Lines];
        presenter.UserSwipesBack();
        gate.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await task);

        Assert.Equal(["settings", "details", "edit"], shownWhileWaiting);
        Assert.Empty(raised);
        Assert.Equal(["home", "old"], presenter.Lines);

        presenter.UserSwipesBack();
        NavigationReconciliation reported = Assert.Single(raised);
        Assert.Same(before, reported.BaseState);
        Assert.Equal(Stack("home"), reported.TargetState);
    }

    // A reconciliation that comes back is taken only for the last report, by its state itself. An earlier report is
    // out of date also where the surface shows a state equal to its target again: here the user leaves, comes back
    // and leaves again, so that the first and the third report have equal target states.
    [Fact]
    public async Task AnEarlierReportIsOutOfDateAlsoWhereTheSurfaceShowsItsStateAgain()
    {
        var presenter = new LinesPresenter();
        NavigationState shown = Stack("home", "item-1");
        await Apply(presenter, new NavigationPlan(shown), NavigationState.Empty);
        presenter.Changes.Clear();
        var raised = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (_, arguments) => raised.Add(arguments.Reconciliation);

        presenter.UserShows(NavigationReconciliationSource.BranchChanged, 1);
        presenter.UserShows(NavigationReconciliationSource.Unknown, 2);
        presenter.UserShows(NavigationReconciliationSource.HostBack, 1);

        Assert.Equal(3, raised.Count);
        Assert.All(raised, reconciliation => Assert.Same(shown, reconciliation.BaseState));
        Assert.Equal(raised[0].TargetState, raised[2].TargetState);
        Assert.NotSame(raised[0].TargetState, raised[2].TargetState);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Reconcile(presenter, raised[0]));
        await Reconcile(presenter, raised[2]);
        Assert.Empty(presenter.Changes);
        Assert.Equal(["home"], presenter.Lines);
    }

    // Two reports can have the same target state, the same instance: here the user leaves and comes back twice, and
    // each return leads to the state the reports start from, which is given as it is. The presenter tells the two
    // by the reconciliation that its context has, and takes only the later.
    [Fact]
    public async Task ReportsWithTheSameTargetStateAreToldApartByTheReconciliation()
    {
        var presenter = new LinesPresenter();
        NavigationState shown = Stack("home", "item-1");
        await Apply(presenter, new NavigationPlan(shown), NavigationState.Empty);
        presenter.Changes.Clear();
        var raised = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (_, arguments) => raised.Add(arguments.Reconciliation);

        presenter.UserShows(NavigationReconciliationSource.BranchChanged, 1);
        presenter.UserShows(NavigationReconciliationSource.BranchChanged, 2);
        presenter.UserShows(NavigationReconciliationSource.BranchChanged, 1);
        presenter.UserShows(NavigationReconciliationSource.HostBack, 2);

        Assert.Equal(4, raised.Count);
        Assert.Same(shown, raised[1].TargetState);
        Assert.Same(shown, raised[3].TargetState);
        Assert.NotSame(raised[1], raised[3]);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Reconcile(presenter, raised[1]));
        await Reconcile(presenter, raised[3]);
        Assert.Empty(presenter.Changes);
        Assert.Equal(["home", "item-1"], presenter.Lines);
    }

    // A reconciliation that the presenter did not report itself, and that comes while it has reported nothing since
    // the last plan, is checked against the surface alone. One that comes while a report of the presenter is
    // outstanding is refused: it is not the last that was reported.
    [Fact]
    public async Task AReconciliationThePresenterDidNotReportIsTakenOnlyWhereNoReportIsOutstanding()
    {
        var presenter = new LinesPresenter();
        NavigationState shown = Stack("home", "item-1");
        await Apply(presenter, new NavigationPlan(shown), NavigationState.Empty);
        var foreign = new NavigationReconciliation(shown, shown, NavigationReconciliationSource.Unknown);
        var raised = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (_, arguments) => raised.Add(arguments.Reconciliation);

        await Reconcile(presenter, foreign);
        presenter.UserShows(NavigationReconciliationSource.BranchChanged, 1);
        presenter.UserShows(NavigationReconciliationSource.BranchChanged, 2);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Reconcile(presenter, foreign));
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await Apply(
                presenter, new NavigationPlan(shown, NavigationPlanKind.Reconcile, false, null), shown));
        await Reconcile(presenter, raised[1]);
    }

    // With nobody listening, a change of the user is not reported, and the surface goes on showing it. The next
    // report gives the whole state the surface shows then, with the change that was not reported.
    [Fact]
    public async Task AChangeThatNobodyHeardOfIsInTheNextReport()
    {
        var presenter = new LinesPresenter();
        NavigationState shown = Stack("home", "item-1", "item-2");
        await Apply(presenter, new NavigationPlan(shown), NavigationState.Empty);

        presenter.UserSwipesBack();
        IReadOnlyList<string> unheard = [.. presenter.Lines];
        NavigationReconciliation? reported = null;
        presenter.ReconciliationRequested += (_, arguments) => reported = arguments.Reconciliation;
        presenter.UserSwipesBack();

        Assert.Equal(["home", "item-1"], unheard);
        Assert.NotNull(reported);
        Assert.Same(shown, reported.BaseState);
        Assert.Equal(Stack("home"), reported.TargetState);
    }

    // A presenter that has not carried out a plan has no state to report from, and reports nothing.
    [Fact]
    public void APresenterThatHasCarriedOutNoPlanReportsNothing()
    {
        var presenter = new LinesPresenter();
        presenter.HostPutsALineOnTheSurface("stray");
        var raised = 0;
        presenter.ReconciliationRequested += (_, _) => raised++;

        presenter.UserSwipesBack();

        Assert.Equal(0, raised);
    }

    // A presenter raises the event for a change of the user only: carrying out a plan raises nothing, whatever its
    // kind.
    [Fact]
    public async Task APresenterReportsOnlyWhatTheUserChanged()
    {
        var presenter = new LinesPresenter();
        var raised = 0;
        presenter.ReconciliationRequested += (_, _) => raised++;
        NavigationState item = Stack("home", "item-1");

        await Apply(presenter, new NavigationPlan(item), NavigationState.Empty);
        await Apply(presenter, new NavigationPlan(item, NavigationPlanKind.Refresh, false, null), item);
        await Apply(presenter, Plan(NavigationPlanKind.Back, "home"), item);

        Assert.Equal(0, raised);
        Assert.Equal(["home"], presenter.Lines);
    }

    private static async Task<LinesPresenter> Showing(params string[] ids)
    {
        var presenter = new LinesPresenter();
        await Apply(presenter, new NavigationPlan(Stack(ids)), NavigationState.Empty);
        presenter.Changes.Clear();
        return presenter;
    }

    private static ValueTask Apply(LinesPresenter presenter, NavigationPlan plan, NavigationState current)
    {
        return presenter.ApplyAsync(
            plan, new NavigationPresentationContext(current, "operation-1"), TestContext.Current.CancellationToken);
    }

    // Gives a reconciliation back to the presenter as a router does: as a plan of the kind Reconcile for its target
    // state, with its reason, and a context that has the state it was reported from and the reconciliation itself.
    private static ValueTask Reconcile(LinesPresenter presenter, NavigationReconciliation reconciliation)
    {
        return presenter.ApplyAsync(
            new NavigationPlan(reconciliation.TargetState, NavigationPlanKind.Reconcile, false, reconciliation.Reason),
            new NavigationPresentationContext(reconciliation.BaseState, "operation-1", reconciliation),
            TestContext.Current.CancellationToken);
    }

    private static NavigationPlan Plan(NavigationPlanKind kind, params string[] ids)
    {
        return new NavigationPlan(Stack(ids), kind, contextualFallback: false, reason: null);
    }

    private static NavigationState Stack(params string[] ids)
    {
        return new NavigationState([new WindowNode("main", new StackNode("root", ids.Select(Entry)))]);
    }

    private static RouteEntry Entry(string id)
    {
        return new RouteEntry(id, new PageRoute(id));
    }

    // A presenter for no window, or one window with one stack and no modal. Its navigation surface is a list of
    // lines, one for each entry, and it records each change it makes to that surface.
    private sealed class LinesPresenter : INavigationPresenter
    {
        private readonly List<string> _lines = [];

        // The state a change of the user is reported from: the target state of the last plan this presenter carried
        // out. It is kept to report such a change, and never shown again in place of the state of a plan.
        private NavigationState? _carriedOut;

        // The last report this presenter raised since it last carried out a plan. A reconciliation that comes back
        // is taken only where it is that report.
        private NavigationReconciliation? _lastReported;

        // Whether a plan is being carried out, and whether the user changed the surface in that time.
        private bool _carryingOut;
        private bool _disturbed;

        public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested;

        public IReadOnlyList<string> Lines => _lines;

        public List<string> Changes { get; } = [];

        public (string Id, Exception Exception)? FailsToAdd { get; set; }

        public Task? WaitsBeforeChanging { get; set; }

        public Task? WaitsAfterChanging { get; set; }

        public Action<string>? AfterEachChange { get; set; }

        public bool LooksAtTheToken { get; set; } = true;

        // What the user does on the surface directly, which is not the presenter's change. The presenter reports
        // it once the surface shows it, where somebody listens and it has a state to report from. What it reports
        // is the whole state the surface now shows: the entries of the state it reports from that still have a line.
        public void UserSwipesBack()
        {
            UserShows(NavigationReconciliationSource.HostBack, _lines.Count - 1);
        }

        // The user makes the surface show the first lines of the state the presenter last carried out, by whatever
        // the source says. While a plan is being carried out the surface is the presenter's: a change of the user
        // that takes effect then is not reported, and makes the plan fail.
        public void UserShows(NavigationReconciliationSource source, int count)
        {
            if (_carryingOut)
            {
                _lines.RemoveRange(count, _lines.Count - count);
                _disturbed = true;
                return;
            }

            if (_carriedOut is not { ActiveWindow: { } window } before)
            {
                _lines.RemoveRange(count, _lines.Count - count);
                return;
            }

            var stack = (StackNode)window.Root!;
            _lines.Clear();
            _lines.AddRange(stack.Entries.Take(count).Select(entry => entry.Id));
            if (ReconciliationRequested is not { } handler)
                return;

            // Where the surface shows every entry again, the state it shows is the one the report starts from, and
            // is given as it is, so that two reports can have the same target state.
            NavigationState after = count == stack.Entries.Count
                ? before
                : before.WithWindow(window.WithRoot(stack.WithEntries(stack.Entries.Take(count))));
            _lastReported = new NavigationReconciliation(before, after, source);
            NavigationReconciliationRequestedEventArgs.Raise(this, handler, _lastReported);
        }

        // A line that is on the surface before the presenter has carried out any plan.
        public void HostPutsALineOnTheSurface(string id)
        {
            _lines.Add(id);
        }

        // What a host does when it makes its native artifacts anew: the surface is there again, with nothing in it.
        public void HostRecreatesTheSurface()
        {
            _lines.Clear();
        }

        public async ValueTask ApplyAsync(
            NavigationPlan plan,
            NavigationPresentationContext context,
            CancellationToken cancellationToken = default)
        {
            // A plan of a shape this presenter cannot show is refused before anything changes.
            string[] target = IdsOf(plan.TargetState);
            if (!LooksAtTheToken)
                cancellationToken = CancellationToken.None;

            cancellationToken.ThrowIfCancellationRequested();

            if (plan.Kind is NavigationPlanKind.Reconcile)
            {
                // The surface shows the target state already: make sure of it, and change nothing. Where this
                // presenter has reported since the last plan, only the last report is taken, which the context
                // has: an earlier one is out of date, also where the surface shows its state again.
                if (!_lines.SequenceEqual(target))
                    throw new InvalidOperationException("The surface does not show the state to reconcile.");

                if (_lastReported is not null && !ReferenceEquals(context.Reconciliation, _lastReported))
                    throw new InvalidOperationException("The reconciliation is not the last that was reported.");

                _carriedOut = plan.TargetState;
                _lastReported = null;
                return;
            }

            // What the surface shows now, to put back where the change cannot be finished.
            string[] before = [.. _lines];
            _carryingOut = true;
            _disturbed = false;
            try
            {
                if (WaitsBeforeChanging is { } wait)
                    await wait;

                ThrowIfTheUserChangedTheSurface();

                // A refresh shows every line anew; any other plan keeps the lines that both have.
                int kept = 0;
                if (plan.Kind is not NavigationPlanKind.Refresh)
                {
                    while (kept < before.Length && kept < target.Length && before[kept] == target[kept])
                        kept++;
                }

                Change(target, kept, cancellationToken);

                // The surface shows the target state, but the work is not done until what the presenter waits for
                // is: until then it still stops where the token is cancelled.
                if (WaitsAfterChanging is { } transition)
                {
                    await transition;
                    cancellationToken.ThrowIfCancellationRequested();
                }

                ThrowIfTheUserChangedTheSurface();
                _carriedOut = plan.TargetState;
                _lastReported = null;
                _carryingOut = false;
            }
            catch
            {
                _carryingOut = false;
                int kept = 0;
                while (kept < _lines.Count && kept < before.Length && _lines[kept] == before[kept])
                    kept++;

                FailsToAdd = null;
                AfterEachChange = null;
                Change(before, kept, CancellationToken.None);
                throw;
            }
        }

        // A change of the user that took effect while the plan was carried out: the surface cannot be taken to show
        // the target state, so the plan fails, and what the surface showed when the presenter was called is put back.
        private void ThrowIfTheUserChangedTheSurface()
        {
            if (_disturbed)
                throw new InvalidOperationException("The user changed the surface while a plan was carried out.");
        }

        private static string[] IdsOf(NavigationState state)
        {
            if (state.Windows.Count == 0)
                return [];

            if (state.Windows.Count != 1 || state.ActiveWindow is not { Root: StackNode stack, Modals.Count: 0 })
                throw new NotSupportedException("This presenter shows one stack in one window, with no modal.");

            return [.. stack.Entries.Select(entry => entry.Id)];
        }

        // Removes the lines over the first that are kept, and adds those of the target.
        private void Change(string[] target, int kept, CancellationToken cancellationToken)
        {
            for (int i = _lines.Count - 1; i >= kept; i--)
            {
                string id = _lines[i];
                _lines.RemoveAt(i);
                Record($"remove {id}");
            }

            foreach (string id in target.Skip(kept))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (FailsToAdd is { } fails && fails.Id == id)
                    throw fails.Exception;

                _lines.Add(id);
                Record($"add {id}");
            }
        }

        private void Record(string change)
        {
            Changes.Add(change);
            AfterEachChange?.Invoke(change);
        }
    }

    // A presenter whose method is not asynchronous, and throws from the call.
    private sealed class ThrowingPresenter(Exception exception) : INavigationPresenter
    {
        public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested
        {
            add { }
            remove { }
        }

        public ValueTask ApplyAsync(
            NavigationPlan plan,
            NavigationPresentationContext context,
            CancellationToken cancellationToken = default)
        {
            throw exception;
        }
    }

    private sealed record PageRoute(string Name) : AppRoute;
}
