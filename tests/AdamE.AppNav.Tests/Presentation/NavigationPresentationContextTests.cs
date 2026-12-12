using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Presentation;

public sealed class NavigationPresentationContextTests
{
    private const string Secret = "secret-7f3a";

    [Fact]
    public void AContextKeepsThePartsItIsGiven()
    {
        NavigationState state = Home();

        var context = new NavigationPresentationContext(state, "operation-1");

        Assert.Null(context.Leases);
        Assert.Same(state, context.CurrentState);
        Assert.Equal("operation-1", context.OperationId);
    }

    // A context for a plan that carries out a reconciliation has that reconciliation, the same one. A context made
    // without one has none.
    [Fact]
    public void AContextKeepsTheReconciliationItIsGiven()
    {
        NavigationState state = Home();
        var reconciliation = new NavigationReconciliation(
            state, NavigationState.Empty, NavigationReconciliationSource.Unknown);

        var with = new NavigationPresentationContext(state, "operation-1", reconciliation);
        var without = new NavigationPresentationContext(state, "operation-1", null);

        Assert.Null(with.Leases);
        Assert.Same(reconciliation, with.Reconciliation);
        Assert.Same(state, with.CurrentState);
        Assert.Equal("operation-1", with.OperationId);
        Assert.Null(without.Reconciliation);
        Assert.Null(new NavigationPresentationContext(state, "operation-1").Reconciliation);
    }

    [Fact]
    public void AnEqualButDistinctBaseStateIsRejected()
    {
        NavigationState state = Home();
        var reconciliation = new NavigationReconciliation(
            Home(), NavigationState.Empty, NavigationReconciliationSource.Unknown);

        Assert.Equal(state, reconciliation.BaseState);
        Assert.NotSame(state, reconciliation.BaseState);
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationPresentationContext(state, "operation-1", reconciliation));

        Assert.Equal("reconciliation", exception.ParamName);
    }

    [Fact]
    public void TheArgumentsAreCheckedInOrderWithAReconciliation()
    {
        NavigationState state = Home();
        var reconciliation = new NavigationReconciliation(
            NavigationState.Empty, state, NavigationReconciliationSource.Unknown);

        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationPresentationContext(null!, " ", reconciliation)).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationPresentationContext(state, null!, reconciliation)).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentException>(
                () => new NavigationPresentationContext(state, " ", reconciliation)).ParamName);
    }

    [Fact]
    public void TheStateOfAContextCanHaveNoWindow()
    {
        var context = new NavigationPresentationContext(NavigationState.Empty, "operation-1");

        Assert.Same(NavigationState.Empty, context.CurrentState);
        Assert.Null(context.CurrentState.ActiveWindow);
    }

    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        NavigationState state = Home();

        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(() => new NavigationPresentationContext(null!, " ")).ParamName);
        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(() => new NavigationPresentationContext(null!, null!)).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentNullException>(() => new NavigationPresentationContext(state, null!)).ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public void AnOperationIdThatIsBlankIsRejected(string operationId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationPresentationContext(Home(), operationId));

        Assert.Equal("operationId", exception.ParamName);
    }

    // An operation id is kept exactly as given, with any white space around it.
    [Theory]
    [InlineData(" op 1 ")]
    [InlineData("\top-1\n")]
    [InlineData("\r\n op \t")]
    public void AnOperationIdIsKeptExactlyAsGiven(string operationId)
    {
        Assert.Equal(operationId, new NavigationPresentationContext(Home(), operationId).OperationId);
    }

    [Fact]
    public void AnOperationIdCanBeOfAnyLength()
    {
        string longId = new('x', 100_000);

        Assert.Equal(longId, new NavigationPresentationContext(Home(), longId).OperationId);
    }

    // A context is compared by reference, and prints nothing it holds.
    [Fact]
    public void AContextIsComparedByReferenceAndPrintsOnlyItsTypeName()
    {
        NavigationState state = Home();
        var first = new NavigationPresentationContext(state, Secret);
        var second = new NavigationPresentationContext(state, Secret);

        Assert.NotEqual(first, second);
        Assert.False(first.Equals(second));
        Assert.True(first.Equals(first));
        Assert.Equal("AdamE.AppNav.Presentation.NavigationPresentationContext", first.ToString());
    }

    // The messages of the exceptions the constructor raises contain no part of the context: no id of the state, no
    // value of a route, and nothing of the operation id.
    [Fact]
    public void TheMessagesOfTheConstructorContainNoPartOfTheContext()
    {
        var state = new NavigationState(
        [
            new WindowNode(
                $"window-{Secret}",
                new StackNode($"stack-{Secret}", [new RouteEntry($"entry-{Secret}", new ItemRoute(Secret))])),
        ]);

        ArgumentException blank = Assert.Throws<ArgumentException>(
            () => new NavigationPresentationContext(state, " "));
        ArgumentNullException noId = Assert.Throws<ArgumentNullException>(
            () => new NavigationPresentationContext(state, null!));
        ArgumentNullException noState = Assert.Throws<ArgumentNullException>(
            () => new NavigationPresentationContext(null!, Secret));
        const string baseId = "private-base-9a1c";
        var baseState = new NavigationState(
            [new WindowNode(baseId, new StackNode("root", [new RouteEntry("home", new HomeRoute())]))]);
        var reconciliation = new NavigationReconciliation(
            baseState, state, NavigationReconciliationSource.Unknown, Secret);
        ArgumentException wrongBase = Assert.Throws<ArgumentException>(
            () => new NavigationPresentationContext(state, Secret, reconciliation));

        Assert.Equal("reconciliation", wrongBase.ParamName);
        Assert.DoesNotContain(baseId, wrongBase.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, wrongBase.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, blank.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, noId.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, noState.Message, StringComparison.Ordinal);
    }

    private static NavigationState Home()
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry("home", new HomeRoute())]))]);
    }

    private sealed record HomeRoute : AppRoute;

    private sealed record ItemRoute(string ItemId) : AppRoute;
}
