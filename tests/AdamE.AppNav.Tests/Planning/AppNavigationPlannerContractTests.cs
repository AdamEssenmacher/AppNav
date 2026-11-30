using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

// The planner contract is an interface, with no code of its own to test, and what a caller does with a plan is the
// router's to test. These tests check the other side: that a planner can be written, as an app writes one, that
// keeps every rule the contract gives a planner, from nothing but what the contract hands it. Each test names one
// rule and shows a planner keeping it, so that a change to the context or to the plan that made a rule impossible
// to keep would fail here.
public sealed class AppNavigationPlannerContractTests
{
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    // The destination is the context's: its route, with its metadata on the entry made for it. The plan is a
    // navigation, and its target state is the whole state, made from the current one, which is left as it was.
    [Fact]
    public async Task APlannerCanPushTheContextsRouteWithItsMetadata()
    {
        IAppNavigationPlanner planner = new StackPlanner();
        ProductRoute route = new("42");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        NavigationState current = Home();

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(route, metadata, current, RouterNavigationDisposition.Contextual),
            TestContext.Current.CancellationToken);

        Assert.Equal(NavigationPlanKind.Navigate, plan.Kind);
        Assert.False(plan.ContextualFallback);
        var stack = Assert.IsType<StackNode>(plan.TargetState.ActiveWindow!.Root);
        Assert.Equal(2, stack.Entries.Count);
        Assert.Same(route, stack.Top.Route);
        Assert.Same(metadata, stack.Top.Metadata);
        Assert.Single(((StackNode)current.ActiveWindow!.Root!).Entries);
    }

    // For a request made for a URI the request has no route, so a planner that read the destination from the request
    // would have nothing: the context's route and metadata are all there is.
    [Fact]
    public async Task APlannerCanPlanARequestMadeForAUriFromTheContextAlone()
    {
        IAppNavigationPlanner planner = new StackPlanner();
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("/products/42?campaign=spring", UriKind.Relative),
            NavigationRequestSource.AppLink,
            timestamp: Noon);
        ProductRoute route = new("42");
        RouteMetadata read = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationPlan plan = await planner.CreatePlanAsync(
            new NavigationPlanningContext(request, route, read, Home(), "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Null(request.Route);
        RouteEntry top = ((StackNode)plan.TargetState.ActiveWindow!.Root!).Top;
        Assert.Same(route, top.Route);
        Assert.Same(read, top.Metadata);
    }

    // A planner chooses the id of each entry it adds, and one no other entry has: the same route planned twice is
    // two entries, and the entries carried over keep their ids.
    [Fact]
    public async Task APlannerCanShowTheSameRouteTwiceUnderTwoIds()
    {
        IAppNavigationPlanner planner = new StackPlanner();
        ProductRoute route = new("42");

        NavigationPlan first = await planner.CreatePlanAsync(
            Context(route, RouteMetadata.Empty, Home(), RouterNavigationDisposition.Contextual),
            TestContext.Current.CancellationToken);
        NavigationPlan second = await planner.CreatePlanAsync(
            Context(route, RouteMetadata.Empty, first.TargetState, RouterNavigationDisposition.Contextual),
            TestContext.Current.CancellationToken);

        var before = (StackNode)first.TargetState.ActiveWindow!.Root!;
        var after = (StackNode)second.TargetState.ActiveWindow!.Root!;
        Assert.Equal(3, after.Entries.Count);
        Assert.Equal(route, after.Entries[1].Route);
        Assert.Equal(route, after.Entries[2].Route);
        Assert.NotEqual(after.Entries[1].Id, after.Entries[2].Id);
        Assert.Same(before.Entries[0], after.Entries[0]);
        Assert.Same(before.Entries[1], after.Entries[1]);
    }

    // A navigation that changes nothing is still a plan: its target state is the current state of the context.
    [Fact]
    public async Task APlannerCanReturnTheCurrentStateWhenThereIsNothingToChange()
    {
        IAppNavigationPlanner planner = new StackPlanner();
        NavigationState current = Home();

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(new SettingsRoute(), RouteMetadata.Empty, current, RouterNavigationDisposition.Contextual),
            TestContext.Current.CancellationToken);

        Assert.Same(current, plan.TargetState);
        Assert.Equal(NavigationPlanKind.Navigate, plan.Kind);
    }

    // The current state can have no window. A planner that then cannot add to where the app is shows the destination
    // in its declared shape and marks the plan as a fallback.
    [Fact]
    public async Task APlannerCanFallBackFromAnEmptyStateAndSaySo()
    {
        IAppNavigationPlanner planner = new StackPlanner();

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(
                new ProductRoute("42"),
                RouteMetadata.Empty,
                NavigationState.Empty,
                RouterNavigationDisposition.Contextual),
            TestContext.Current.CancellationToken);

        Assert.True(plan.ContextualFallback);
        Assert.Equal(NavigationPlanKind.Navigate, plan.Kind);
        Assert.Equal("Declared shape", plan.Reason);
        Assert.Equal(2, ((StackNode)plan.TargetState.ActiveWindow!.Root!).Entries.Count);
    }

    // The disposition is the request's to read. A request that asked for the declared shape gets it, and the plan is
    // not a fallback.
    [Fact]
    public async Task APlannerCanReadTheDispositionAndPlanACanonicalRequestWithoutAFallback()
    {
        IAppNavigationPlanner planner = new StackPlanner();
        NavigationPlan pushed = await planner.CreatePlanAsync(
            Context(new ProductRoute("1"), RouteMetadata.Empty, Home(), RouterNavigationDisposition.Contextual),
            TestContext.Current.CancellationToken);

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(
                new ProductRoute("2"),
                RouteMetadata.Empty,
                pushed.TargetState,
                RouterNavigationDisposition.Canonical),
            TestContext.Current.CancellationToken);

        Assert.False(plan.ContextualFallback);
        var stack = (StackNode)plan.TargetState.ActiveWindow!.Root!;
        Assert.Equal(2, stack.Entries.Count);
        Assert.Equal(new ProductRoute("2"), stack.Top.Route);

        // The settings entry is carried over into the declared shape, not made anew.
        Assert.Same(((StackNode)pushed.TargetState.ActiveWindow!.Root!).Entries[0], stack.Entries[0]);
    }

    // The window is the request's to read as well, and what one that is not the active window means is the planner's
    // to decide. This planner has one window, so it treats a request for another as it does an empty state.
    [Fact]
    public async Task APlannerCanReadTheWindowOfTheRequest()
    {
        IAppNavigationPlanner planner = new StackPlanner();
        ProductRoute route = new("42");
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route,
            NavigationRequestSource.InAppCommand,
            disposition: RouterNavigationDisposition.Contextual,
            windowId: "other",
            timestamp: Noon);

        NavigationPlan plan = await planner.CreatePlanAsync(
            new NavigationPlanningContext(request, route, request.Metadata, Home(), "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.True(plan.ContextualFallback);
        Assert.Equal("main", plan.TargetState.ActiveWindowId);
    }

    // A planner that cannot plan a route throws; it does not return a plan. The exception can be thrown by the call
    // itself or carried by the task, and awaiting the call gives it either way.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APlannerCanRefuseARouteByThrowingFromTheCallOrThroughTheTask(bool throughTheTask)
    {
        IAppNavigationPlanner planner = new StackPlanner { FailsThroughTheTask = throughTheTask };
        NavigationPlanningContext context = Context(
            new FileRoute(null),
            RouteMetadata.Empty,
            Home(),
            RouterNavigationDisposition.Contextual);

        NotSupportedException exception = await Assert.ThrowsAsync<NotSupportedException>(
            async () => await planner.CreatePlanAsync(context, TestContext.Current.CancellationToken));

        Assert.Equal("This planner does not plan the route it was given.", exception.Message);
    }

    // A planner that stops because of the token returns a task that is cancelled, or throws: awaiting the call gives
    // an OperationCanceledException with the token either way.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APlannerCanStopBecauseOfTheTokenByThrowingOrThroughTheTask(bool throughTheTask)
    {
        IAppNavigationPlanner planner = new StackPlanner { FailsThroughTheTask = throughTheTask };
        var cancelled = new CancellationToken(canceled: true);

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await planner.CreatePlanAsync(
                Context(new ProductRoute("42"), RouteMetadata.Empty, Home(), RouterNavigationDisposition.Contextual),
                cancelled));

        Assert.Equal(cancelled, exception.CancellationToken);
    }

    private static NavigationPlanningContext Context(
        AppRoute route,
        RouteMetadata metadata,
        NavigationState current,
        RouterNavigationDisposition disposition)
    {
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route, NavigationRequestSource.InAppCommand, metadata, disposition, timestamp: Noon);
        return new NavigationPlanningContext(request, route, metadata, current, "operation-1");
    }

    // The state of an app that shows its settings screen as the root of its one window.
    private static NavigationState Home()
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry("settings", new SettingsRoute())]))]);
    }

    // A planner written by hand, for an app of one window, "main", with one stack whose root is the settings screen.
    // It keeps no state of its own between calls, reads only its context, changes nothing, and returns the whole
    // state the app is to be in.
    private sealed class StackPlanner : IAppNavigationPlanner
    {
        // How this planner fails, for a route it does not plan and for a cancelled token: by throwing from the call,
        // or through the task.
        public bool FailsThroughTheTask { get; init; }

        public ValueTask<NavigationPlan> CreatePlanAsync(
            NavigationPlanningContext context,
            CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return FailsThroughTheTask
                    ? ValueTask.FromCanceled<NavigationPlan>(cancellationToken)
                    : throw new OperationCanceledException(cancellationToken);
            }

            NavigationState current = context.CurrentState;
            switch (context.Route)
            {
                // The settings screen is always the root, so asking for it where it is on top changes nothing.
                case SettingsRoute when current.ActiveWindow is { Root: StackNode { Top.Route: SettingsRoute } }:
                    return ValueTask.FromResult(new NavigationPlan(current));

                case ProductRoute product:
                    // An id of its own for each entry, so that the same product can be shown twice.
                    RouteEntry entry = new($"product-{Guid.NewGuid():N}", product, context.Metadata);
                    bool contextual = context.Request.Disposition is not RouterNavigationDisposition.Canonical;
                    bool forThisWindow = context.Request.WindowId is null or "main";
                    if (contextual && forThisWindow && current.ActiveWindow is { Root: StackNode stack } window)
                    {
                        NavigationState pushed = current.WithWindow(window.WithRoot(stack.Push(entry)));
                        return ValueTask.FromResult(new NavigationPlan(pushed));
                    }

                    // The declared shape of a product: over the settings screen, in the one window. It is a fallback
                    // when the request asked for the product to be added to where the app is. The settings entry is
                    // carried over when the state has one, so that it keeps its id and stays the same occurrence.
                    RouteEntry settings = current.ActiveWindow is { Root: StackNode { Entries: [var root, ..] } }
                        ? root
                        : new RouteEntry("settings", new SettingsRoute());
                    NavigationState declared = new(
                    [
                        new WindowNode("main", new StackNode("root", [settings, entry])),
                    ]);
                    return ValueTask.FromResult(
                        new NavigationPlan(declared, NavigationPlanKind.Navigate, contextual, "Declared shape"));

                default:
                    var refused = new NotSupportedException("This planner does not plan the route it was given.");
                    return FailsThroughTheTask
                        ? ValueTask.FromException<NavigationPlan>(refused)
                        : throw refused;
            }
        }
    }
}
