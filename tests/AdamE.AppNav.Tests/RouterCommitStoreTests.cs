using System.Collections;
using System.Reflection;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests;

public sealed class RouterCommitStoreTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NavigationKeepsThePlanningInputAndReportsBothFallbacksIndependently(bool routing, bool contextual)
    {
        RouterCommitStore store = new(NavigationState.Empty, 1);
        var request = RouterNavigationRequest.FromUri(new Uri("https://example.org/product"), NavigationRequestSource.Push);
        var input = new ProductRoute("secret");
        ResolvedNavigationRequest resolved = new(request, input, RouteMetadata.Empty, routing);
        NavigationState opened = State(new SettingsRoute());
        NavigationPlan plan = new(opened, NavigationPlanKind.Navigate, contextual, "Custom planner");

        var prepared = store.PrepareNavigation(" op ", plan, resolved);
        prepared.Publish();

        NavigationResult result = prepared.Result;
        Assert.Equal(" op ", result.OperationId);
        Assert.Same(input, result.ResolvedRoute);
        Assert.Same(plan, result.Plan);
        Assert.Same(opened, result.CommittedState);
        Assert.Same(opened, store.Current.State);
        Assert.True(result.Presented);
        Assert.Equal(routing, result.UsedFallback);
        Assert.Equal(typeof(NavigationResult).FullName, result.ToString());

        NavigationHistoryEntry entry = Assert.Single(store.Current.History);
        Assert.Equal(result.OperationId, entry.OperationId);
        Assert.Equal(NavigationPlanKind.Navigate, entry.Kind);
        Assert.Equal(NavigationRequestSource.Push, entry.Source);
        Assert.Equal(routing, entry.UsedFallback);
        Assert.Equal(contextual, entry.ContextualFallback);
        Assert.Equal(typeof(NavigationHistoryEntry).FullName, entry.ToString());
    }

    [Fact]
    public void ReconciliationAdoptsTheReportedStateWithoutARequest()
    {
        RouterCommitStore store = new(NavigationState.Empty, 1);
        NavigationPlan plan = new(State(new SettingsRoute()), NavigationPlanKind.Reconcile, false, null);

        var prepared = store.PrepareReconciliation("report", plan);
        prepared.Publish();

        Assert.Same(plan, prepared.Result.Plan);
        Assert.Same(plan.TargetState, store.Current.State);
        Assert.Null(prepared.Result.ResolvedRoute);
        Assert.False(prepared.Result.Presented);
        Assert.False(prepared.Result.UsedFallback);
        NavigationHistoryEntry entry = Assert.Single(store.Current.History);
        Assert.Equal("report", entry.OperationId);
        Assert.Equal(NavigationPlanKind.Reconcile, entry.Kind);
        Assert.Equal(NavigationRequestSource.HostReconciliation, entry.Source);
        Assert.False(entry.UsedFallback);
        Assert.False(entry.ContextualFallback);
    }

    [Fact]
    public void DiscardingAPreparedCommitLeavesStateAndFullHistoryUntouched()
    {
        NavigationState initial = State(new SettingsRoute());
        RouterCommitStore store = new(initial, 1);
        Assert.Same(initial, store.Current.State);
        Assert.Empty(store.Current.History);

        store.PrepareNavigation("first", new NavigationPlan(initial), Resolve()).Publish();
        var before = store.Current;
        _ = store.PrepareNavigation("abandoned", new NavigationPlan(NavigationState.Empty), Resolve());
        Assert.Same(before, store.Current);

        NavigationState equal = State(new SettingsRoute());
        Assert.Equal(initial, equal);
        var next = store.PrepareNavigation("next", new NavigationPlan(equal), Resolve());
        Assert.Same(before, store.Current);
        next.Publish();

        Assert.Same(initial, before.State);
        Assert.Equal("first", Assert.Single(before.History).OperationId);
        Assert.Same(equal, store.Current.State);
        Assert.Equal("next", Assert.Single(store.Current.History).OperationId);
    }

    [Fact]
    public void HistoryEvictsOldestFirstAndReadersKeepTheirSnapshot()
    {
        RouterCommitStore store = new(NavigationState.Empty, 2);
        NavigationPlan plan = new(NavigationState.Empty);
        store.PrepareNavigation("a", plan, Resolve()).Publish();
        store.PrepareNavigation("b", plan, Resolve()).Publish();
        var earlier = store.Current.History;

        store.PrepareNavigation("c", plan, Resolve()).Publish();
        var later = store.Current.History;
        store.PrepareNavigation("d", plan, Resolve()).Publish();

        Assert.Equal(["a", "b"], earlier.Select(entry => entry.OperationId));
        Assert.Equal(["b", "c"], later.Select(entry => entry.OperationId));
        Assert.Equal(["c", "d"], store.Current.History.Select(entry => entry.OperationId));
        Assert.Same(earlier[1], later[0]);
        Assert.False(later is ICollection);
        Assert.False(later is ICollection<NavigationHistoryEntry>);
    }

    [Fact]
    public void HistoryEntriesKeepOnlyOneStringAndFourScalarValues()
    {
        // Guard against silently retaining a result, request or other payload in a private field.
        var fields = typeof(NavigationHistoryEntry).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Type[] allowed = [typeof(string), typeof(NavigationPlanKind), typeof(NavigationRequestSource), typeof(bool), typeof(bool)];
        Assert.Equal(allowed.OrderBy(type => type.Name), fields.Select(field => field.FieldType).OrderBy(type => type.Name));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void HistoryAllocatesOnlyForEntriesKept(int capacity)
    {
        RouterCommitStore store = new(NavigationState.Empty, capacity);
        NavigationState target = State(new SettingsRoute());
        store.PrepareNavigation("op", new NavigationPlan(target), Resolve()).Publish();
        Assert.Same(target, store.Current.State);
        Assert.Equal(capacity == 0 ? 0 : 1, store.Current.History.Count);
    }

    [Fact]
    public void InvalidInputsFailBeforePublication()
    {
        Assert.Throws<ArgumentNullException>(() => new RouterCommitStore(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouterCommitStore(NavigationState.Empty, -1));
        RouterCommitStore store = new(NavigationState.Empty, 1);
        var before = store.Current;
        NavigationPlan plan = new(NavigationState.Empty);
        Assert.Throws<ArgumentNullException>(() => store.PrepareNavigation(null!, plan, Resolve()));
        Assert.Throws<ArgumentException>(() => store.PrepareNavigation(" ", plan, Resolve()));
        Assert.Throws<ArgumentNullException>(() => store.PrepareNavigation("op", plan, null!));
        Assert.Throws<InvalidOperationException>(() => store.PrepareNavigation("op", null!, Resolve()));
        Assert.Throws<InvalidOperationException>(() => store.PrepareReconciliation("op", plan));
        Assert.Same(before, store.Current);
    }

    [Theory]
    [InlineData(NavigationPlanKind.Back)]
    [InlineData(NavigationPlanKind.Reconcile)]
    [InlineData(NavigationPlanKind.Refresh)]
    public void OnlyANavigationPlanCanCommitARequest(NavigationPlanKind kind)
    {
        RouterCommitStore store = new(NavigationState.Empty, 1);
        var before = store.Current;
        NavigationPlan plan = new(State(new SettingsRoute()), kind, false, "secret");

        var error = Assert.Throws<InvalidOperationException>(() => store.PrepareNavigation("op", plan, Resolve()));
        Assert.DoesNotContain("secret", error.Message);
        if (kind != NavigationPlanKind.Reconcile)
            Assert.Throws<InvalidOperationException>(() => store.PrepareReconciliation("report", plan));

        Assert.Same(before, store.Current);
    }

    [Fact]
    public void PublicationDoesNotAllocate()
    {
        RouterCommitStore store = new(NavigationState.Empty, 1);
        NavigationPlan plan = new(NavigationState.Empty);
        RouterCommitStore.PreparedCommit prepared = store.PrepareNavigation("warmup", plan, Resolve());
        prepared.Publish();

        long bytes = AllocationMeasurement.LeastBytesPerCall(1, _ => prepared.Publish(),
            () => prepared = store.PrepareNavigation("op", plan, Resolve()));

        Assert.Equal(0, bytes);
    }

    private static ResolvedNavigationRequest Resolve()
    {
        var route = new SettingsRoute();
        var request = RouterNavigationRequest.FromRoute(route, NavigationRequestSource.Test);
        return new ResolvedNavigationRequest(request, route, RouteMetadata.Empty);
    }

    private static NavigationState State(AppRoute route)
    {
        return new NavigationState([new WindowNode("main", new StackNode("root", [new RouteEntry("a", route)]))]);
    }
}
