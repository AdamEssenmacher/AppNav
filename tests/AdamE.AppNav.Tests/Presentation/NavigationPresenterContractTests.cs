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
    // state of the context is the state the change started from, which the surface no longer shows.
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

        public IReadOnlyList<string> Lines => _lines;

        public List<string> Changes { get; } = [];

        public (string Id, Exception Exception)? FailsToAdd { get; set; }

        public Task? WaitsBeforeChanging { get; set; }

        public Task? WaitsAfterChanging { get; set; }

        public Action<string>? AfterEachChange { get; set; }

        public bool LooksAtTheToken { get; set; } = true;

        // What the user does on the surface directly, which is not the presenter's change.
        public void UserSwipesBack()
        {
            _lines.RemoveAt(_lines.Count - 1);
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
                // The surface shows the target state already: make sure of it, and change nothing.
                if (!_lines.SequenceEqual(target))
                    throw new InvalidOperationException("The surface does not show the state to reconcile.");

                return;
            }

            if (WaitsBeforeChanging is { } wait)
                await wait;

            // What the surface shows now, to put back where the change cannot be finished.
            string[] before = [.. _lines];
            try
            {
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
            }
            catch
            {
                int kept = 0;
                while (kept < _lines.Count && kept < before.Length && _lines[kept] == before[kept])
                    kept++;

                FailsToAdd = null;
                AfterEachChange = null;
                Change(before, kept, CancellationToken.None);
                throw;
            }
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
