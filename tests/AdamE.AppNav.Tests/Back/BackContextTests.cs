using AdamE.AppNav.Back;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Back;

public sealed class BackContextTests
{
    private const NavigationRequestSource App = NavigationRequestSource.InAppCommand;

    [Theory]
    [InlineData(App, null)]
    [InlineData(NavigationRequestSource.HostBack, " missing ")]
    public void PolicyReceivesTheOriginalOperationAndCandidate(NavigationRequestSource source, string? windowId)
    {
        NavigationState state = NavigationState.Empty;
        BackPlanningContext input = new(state, source, " secret ", windowId);
        NavigationPlan plan = new(state, NavigationPlanKind.Back, false, null);
        BackPolicyContext context = new(input, plan);

        Assert.Same(state, input.CurrentState);
        Assert.Equal(source, input.Source);
        Assert.Equal(" secret ", input.OperationId);
        Assert.Equal(windowId, input.WindowId);
        Assert.Same(input, context.PlanningContext);
        Assert.Same(plan, context.Plan);
        Assert.Equal(typeof(BackPlanningContext).FullName, input.ToString());
        Assert.Equal(typeof(BackPolicyContext).FullName, context.ToString());
    }

    [Fact]
    public void RequiredPartsAreCheckedInOrder()
    {
        Assert.Throws<ArgumentNullException>("currentState", () => new BackPlanningContext(null!, default, null!));
        Assert.Throws<ArgumentNullException>("operationId", () => new BackPlanningContext(NavigationState.Empty, App, null!));
        Assert.Throws<ArgumentNullException>("planningContext", () => new BackPolicyContext(null!, null!));
        BackPlanningContext input = new(NavigationState.Empty, App, "op");
        Assert.Throws<ArgumentNullException>("plan", () => new BackPolicyContext(input, null!));
    }

    [Theory]
    [InlineData(NavigationRequestSource.Unknown)]
    [InlineData(NavigationRequestSource.HostReconciliation)]
    [InlineData(NavigationRequestSource.Test)]
    [InlineData(NavigationRequestSource.AppLink)]
    [InlineData(NavigationRequestSource.Push)]
    [InlineData(NavigationRequestSource.QrCode)]
    [InlineData((NavigationRequestSource)(-1))]
    public void OtherSourcesCannotStartBack(NavigationRequestSource source)
    {
        Assert.Throws<ArgumentOutOfRangeException>("source",
            () => new BackPlanningContext(NavigationState.Empty, source, "", ""));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\u2003")]
    public void IdsCannotBeBlank(string blank)
    {
        Assert.Throws<ArgumentException>("operationId", () => new BackPlanningContext(NavigationState.Empty, App, blank, blank));
        Assert.Throws<ArgumentException>("windowId", () => new BackPlanningContext(NavigationState.Empty, App, "op", blank));
    }

    [Theory]
    [InlineData(NavigationPlanKind.Navigate)]
    [InlineData(NavigationPlanKind.Reconcile)]
    [InlineData(NavigationPlanKind.Refresh)]
    public void APolicyOnlyConsidersBack(NavigationPlanKind kind)
    {
        BackPlanningContext input = new(NavigationState.Empty, App, "secret");
        NavigationPlan plan = new(NavigationState.Empty, kind, false, "secret");
        var error = Assert.Throws<ArgumentException>("plan", () => new BackPolicyContext(input, plan));
        Assert.DoesNotContain("secret", error.Message);
    }
}
