using AdamE.AppNav.Back;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Back;

public sealed class DefaultBackNavigatorTests
{
    private static readonly IBackNavigator Navigator = new DefaultBackNavigator();

    [Fact]
    public async Task ChecksContextThenCancellationEvenWhenThereIsNoWindow()
    {
        using CancellationTokenSource source = new();
        source.Cancel();
        await Assert.ThrowsAsync<ArgumentNullException>("context",
            async () => await Navigator.CreatePlanAsync(null!, source.Token));

        BackPlanningContext input = new(NavigationState.Empty, NavigationRequestSource.HostBack, "op");
        var error = await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await Navigator.CreatePlanAsync(input, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
    }

    [Fact]
    public async Task NoWindowNoRootAndSingleEntryAreUnhandled()
    {
        Assert.Null(await Plan(NavigationState.Empty));
        Assert.Null(await Plan(new NavigationState([new WindowNode("window")])));
        Assert.Null(await Plan(State(Stack("root"))));
    }

    [Theory]
    [InlineData(NavigationRequestSource.InAppCommand)]
    [InlineData(NavigationRequestSource.HostBack)]
    public async Task TargetsExactlyOneWindowWithoutChangingActivation(NavigationRequestSource source)
    {
        WindowNode inactive = new("main", Stack("a", "b"));
        WindowNode active = new("Main", Stack("x", "y", "z"));
        NavigationState state = new([inactive, active], active.Id);

        Assert.Null(await Plan(state, "MAIN", source));
        Assert.Null(await Plan(state, " main ", source));

        var implicitPlan = await Plan(state, null, source);
        Assert.NotNull(implicitPlan);
        Assert.Equal(state.WithWindow(active.WithRoot(Stack("x", "y"))), implicitPlan.TargetState);
        Assert.Same(inactive, implicitPlan.TargetState.Windows[0]);
        Assert.Equal(implicitPlan, await Plan(state, active.Id, source));

        var explicitPlan = await Plan(state, inactive.Id, source);
        Assert.NotNull(explicitPlan);
        Assert.Equal(state.WithWindow(inactive.WithRoot(Stack("a"))), explicitPlan.TargetState);
        Assert.Same(active, explicitPlan.TargetState.ActiveWindow);
        Assert.Same(active, state.ActiveWindow);
        Assert.Same(inactive, state.Windows[0]);
    }

    [Fact]
    public async Task TopModalTraversesItsContentBeforeDismissalEvenWithoutAWindowRoot()
    {
        ModalNode lower = new("lower", Entry("lower-entry"), Stack("one", "two"));
        StackNode home = Stack("home");
        BranchHostNode tabs = Tabs(home, Stack("first", "second"));
        ModalNode top = new("top", Entry("top-entry"), tabs);
        WindowNode window = new("window", null, [lower, top]);
        NavigationState state = new([window]);

        var popped = await Next(state, "Pop stack");
        var expected = Tabs(home, Stack("first"));
        Assert.Equal(state.WithWindow(window.WithModals([lower, top.WithContent(expected)])), popped);
        Assert.Same(top.RouteEntry, popped.ActiveWindow!.TopModal!.RouteEntry);

        var selected = await Next(popped, "Select default branch");
        Assert.Equal(state.WithWindow(window.WithModals([lower, top.WithContent(expected.WithSelectedBranch("Home"))])), selected);
        var dismissed = await Next(selected, "Dismiss modal");
        Assert.Equal(state.WithWindow(window.PopModal()), dismissed);
        Assert.Same(lower, dismissed.ActiveWindow!.TopModal);
        Assert.Same(top, state.ActiveWindow!.TopModal);
    }

    [Fact]
    public async Task ContentlessModalDismissesWithoutPoppingTheRoot()
    {
        NavigationState state = State(Stack("a", "b"));
        WindowNode window = state.ActiveWindow!;
        var presented = state.WithWindow(window.PushModal(new ModalNode("modal", Entry("entry"))));
        Assert.Equal(state, await Next(presented, "Dismiss modal"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("home")]
    public async Task NeverSearchesUnselectedBranches(string? defaultId)
    {
        Assert.Null(await Plan(State(Tabs(Stack("a", "b"), Stack("c"), defaultId))));
    }

    [Fact]
    public async Task InnermostHostReturnsToItsDefaultFirstKeepingAllBranchContent()
    {
        StackNode home = Stack("x", "y");
        BranchHostNode inner = Tabs(Stack("a"), Stack("b"));
        BranchHostNode outer = Tabs(home, inner);

        var first = await Next(State(outer), "Select default branch");
        var expected = Tabs(home, inner.WithSelectedBranch("Home"));
        Assert.Equal(State(expected), first);
        var second = await Next(first, "Select default branch");
        Assert.Equal(State(expected.WithSelectedBranch("Home")), second);
        var host = Assert.IsType<BranchHostNode>(second.ActiveWindow!.Root);
        Assert.Same(home, host.SelectedBranch.Content);
    }

    [Fact]
    public async Task CompactSecondaryTraversesThenClearsBeforePrimaryPops()
    {
        StackNode primary = Stack("a", "b");
        BranchHostNode detail = Tabs(Stack("x"), Stack("y"));
        SplitNode split = new("split", primary, detail);
        var selected = await Next(State(split), "Select default branch");
        Assert.Equal(State(split.WithSecondary(detail.WithSelectedBranch("Home"))), selected);
        var cleared = await Next(selected, "Clear secondary column");
        Assert.Equal(State(new SplitNode("split", primary)), cleared);
        var popped = await Next(cleared, "Pop stack");
        Assert.Equal(State(new SplitNode("split", Stack("a"))), popped);
        Assert.Null(await Plan(popped));
    }

    [Fact]
    public async Task CompactPrimaryKeepsSecondaryAndYieldsToEnclosingHost()
    {
        StackNode secondary = Stack("x", "y");
        SplitNode split = new("split", Stack("a", "b"), secondary, SplitColumn.Primary);
        var popped = await Next(State(split), "Pop stack");
        var exhausted = split.WithPrimary(Stack("a"));
        Assert.Equal(State(exhausted), popped);
        Assert.Null(await Plan(popped));

        BranchHostNode host = Tabs(Stack("home"), exhausted);
        var selected = await Next(State(host), "Select default branch");
        Assert.Equal(State(host.WithSelectedBranch("Home")), selected);
    }

    [Fact]
    public async Task DeepestAllowedPathKeepsTheSameSurvivingEntry()
    {
        RouteEntry root = new("root", new SettingsRoute(), RouteMetadata.Empty.With(new RouteMetadataKey<int>("count"), 42));
        NavigationNode node = new StackNode("stack", [root, Entry("other")]);
        for (int i = 1; i < 64; i++)
        {
            node = new BranchHostNode("tabs", [new NavigationBranch("selected", node)], "selected");
        }

        var target = await Next(State(node), "Pop stack");
        NavigationNode? current = target.ActiveWindow!.Root;
        for (int i = 1; i < 64; i++)
        {
            current = Assert.IsType<BranchHostNode>(current).SelectedBranch.Content;
        }

        Assert.Same(root, Assert.Single(Assert.IsType<StackNode>(current).Entries));
    }

    private static NavigationState State(NavigationNode node) => new([new WindowNode("window", node)]);

    private static RouteEntry Entry(string id) => new(id, new SettingsRoute());

    private static StackNode Stack(params string[] ids) => new("stack", ids.Select(Entry));

    private static BranchHostNode Tabs(NavigationNode home, NavigationNode selected, string? defaultId = "Home") =>
        new("tabs", [new NavigationBranch("Home", home), new NavigationBranch("home", selected)], "home", defaultId);

    private static ValueTask<NavigationPlan?> Plan(
        NavigationState state,
        string? windowId = null,
        NavigationRequestSource source = NavigationRequestSource.InAppCommand) =>
        Navigator.CreatePlanAsync(new BackPlanningContext(state, source, "op", windowId), TestContext.Current.CancellationToken);

    private static async Task<NavigationState> Next(NavigationState state, string reason)
    {
        var plan = await Plan(state);
        Assert.NotNull(plan);
        Assert.Equal(NavigationPlanKind.Back, plan.Kind);
        Assert.False(plan.ContextualFallback);
        Assert.Equal(reason, plan.Reason);
        return plan.TargetState;
    }
}
