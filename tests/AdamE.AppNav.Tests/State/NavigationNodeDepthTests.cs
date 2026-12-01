using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class NavigationNodeDepthTests
{
    [Fact]
    public void AHostChecksTheDeepestBranchEvenWhenItIsNotSelected()
    {
        var host = new BranchHostNode(
            "outer", [new("selected", Stack("one")), new("other", Content(63, "two"))], "selected");

        var tooDeep = new NavigationBranch("other", Content(64, "three"));
        Assert.Throws<ArgumentException>("branches", () =>
            new BranchHostNode("outer", [host.SelectedBranch, tooDeep], "selected"));
        Assert.Throws<ArgumentException>("branches", () => host.WithBranches([host.SelectedBranch, tooDeep]));
        Assert.Throws<ArgumentException>("branch", () => host.WithBranch(tooDeep));
        Assert.Throws<ArgumentException>("branches", () => Wrap(host));
    }

    [Fact]
    public void AParentCountsTheDeepestBranchEvenWhenItComesFirst()
    {
        var host = new BranchHostNode(
            "outer", [new("deep", Content(63, "one")), new("shallow", Stack("two"))], "shallow");

        Assert.Throws<ArgumentException>("branches", () => Wrap(host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothSplitColumnsCountTowardTheDepthOfAnEnclosingHost(bool deepPrimary)
    {
        NavigationNode deep = Content(63, "deep");
        StackNode shallow = Stack("shallow");
        var split = deepPrimary ? new SplitNode("split", deep, shallow) : new SplitNode("split", shallow, deep);

        Assert.Throws<ArgumentException>("branches", () => Wrap(split));
        NavigationNode tooDeep = Wrap(deep);
        Assert.Throws<ArgumentException>("primary", () => new SplitNode("split", tooDeep));
        Assert.Throws<ArgumentException>("secondary", () => new SplitNode("split", shallow, tooDeep));
        Assert.Throws<ArgumentException>("primary", () => split.WithPrimary(tooDeep));
        Assert.Throws<ArgumentException>("secondary", () => split.WithSecondary(tooDeep));
    }

    [Fact]
    public void StateValidationEqualityHashingAndPlanningReachEntriesAtDepth64()
    {
        NavigationState state = MakeState();
        NavigationState equal = MakeState();
        Assert.Equal(state, equal);
        Assert.Equal(state.GetHashCode(), equal.GetHashCode());
        Assert.Throws<ArgumentException>("window", () => state.AddWindow(new WindowNode("other", Stack("modal-leaf"))));

        StackNavigationModel model = new StackNavigationModelBuilder("window", "stack")
            .Map<DepthRoute>(r => r.Id)
            .Build();
        NavigationState plan = model.CreateCanonicalState(state, new DepthRoute("new"), RouteMetadata.Empty, "other");
        Assert.Same(state.ActiveWindow, plan.FindWindow("window"));
        Assert.Equal("new", Assert.IsType<StackNode>(plan.ActiveWindow!.Root).Top.Id);
        Assert.Throws<InvalidOperationException>(() =>
            model.CreateCanonicalState(state, new DepthRoute("root-leaf"), RouteMetadata.Empty, "other"));
        Assert.Throws<InvalidOperationException>(() =>
            model.CreateCanonicalState(state, new DepthRoute("modal-leaf"), RouteMetadata.Empty, "other"));
    }

    private static NavigationState MakeState()
    {
        var root = new SplitNode("split", Stack("primary"), Content(63, "root-leaf"), SplitColumn.Primary);
        var entry = new RouteEntry("modal-entry", new DepthRoute("modal"));
        var modal = new ModalNode("modal", entry, Content(64, "modal-leaf"));
        return new NavigationState([new WindowNode("window", root, [modal])]);
    }

    private static NavigationNode Content(int depth, string entryId)
    {
        NavigationNode node = Stack(entryId);
        for (var level = 1; level < depth; level++)
            node = Wrap(node);

        return node;
    }

    private static BranchHostNode Wrap(NavigationNode node)
    {
        return new BranchHostNode("host", [new NavigationBranch("branch", node)], "branch");
    }

    private static StackNode Stack(string entryId)
    {
        return new StackNode("stack", [new RouteEntry(entryId, new DepthRoute(entryId))]);
    }

    private sealed record DepthRoute(string Id) : AppRoute;
}
