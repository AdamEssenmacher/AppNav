using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Presentation;

public sealed class NavigationReconciliationTests
{
    private const string Secret = "secret-7f3a";

    [Fact]
    public void AReconciliationKeepsThePartsItIsGiven()
    {
        NavigationState before = Stack("home", "item-1");
        NavigationState after = Stack("home");

        var reconciliation = new NavigationReconciliation(
            before, after, NavigationReconciliationSource.HostBack, " Swipe back ");

        Assert.Same(before, reconciliation.BaseState);
        Assert.Same(after, reconciliation.TargetState);
        Assert.Equal(NavigationReconciliationSource.HostBack, reconciliation.Source);
        Assert.Equal(" Swipe back ", reconciliation.Reason);
    }

    [Fact]
    public void AReconciliationMadeWithoutAReasonHasNone()
    {
        var reconciliation = new NavigationReconciliation(
            Stack("home", "item-1"), Stack("home"), NavigationReconciliationSource.ModalDismissed);

        Assert.Null(reconciliation.Reason);
        Assert.Equal(NavigationReconciliationSource.ModalDismissed, reconciliation.Source);
    }

    // The two states can be the same state or equal states, and either can be the empty one: a reconciliation does
    // not say what a change has to be.
    [Fact]
    public void TheStatesOfAReconciliationCanBeEqualOrEmpty()
    {
        NavigationState state = Stack("home");
        NavigationState equal = Stack("home");

        var same = new NavigationReconciliation(state, state, NavigationReconciliationSource.Unknown);
        var equalStates = new NavigationReconciliation(state, equal, NavigationReconciliationSource.Unknown);
        var closed = new NavigationReconciliation(
            state, NavigationState.Empty, NavigationReconciliationSource.Unknown, null);
        var opened = new NavigationReconciliation(
            NavigationState.Empty, state, NavigationReconciliationSource.Unknown, null);

        Assert.Same(same.BaseState, same.TargetState);
        Assert.NotSame(equalStates.BaseState, equalStates.TargetState);
        Assert.Equal(equalStates.BaseState, equalStates.TargetState);
        Assert.Same(NavigationState.Empty, closed.TargetState);
        Assert.Same(NavigationState.Empty, opened.BaseState);
    }

    [Theory]
    [InlineData(NavigationReconciliationSource.Unknown, 0)]
    [InlineData(NavigationReconciliationSource.HostBack, 1)]
    [InlineData(NavigationReconciliationSource.ModalDismissed, 2)]
    [InlineData(NavigationReconciliationSource.BranchChanged, 3)]
    public void TheNumbersOfTheSourcesAreFixed(NavigationReconciliationSource source, int number)
    {
        Assert.Equal(number, (int)source);
        Assert.Equal(4, Enum.GetValues<NavigationReconciliationSource>().Length);
        Assert.Equal(NavigationReconciliationSource.Unknown, default(NavigationReconciliationSource));
    }

    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        NavigationState state = Stack("home");
        var undefined = (NavigationReconciliationSource)4;

        Assert.Equal(
            "baseState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationReconciliation(null!, null!, undefined, " ")).ParamName);
        Assert.Equal(
            "targetState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationReconciliation(state, null!, undefined, " ")).ParamName);
        ArgumentOutOfRangeException source = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationReconciliation(state, state, undefined, " "));
        ArgumentException reason = Assert.Throws<ArgumentException>(
            () => new NavigationReconciliation(state, state, NavigationReconciliationSource.HostBack, " "));

        Assert.Equal("source", source.ParamName);
        Assert.Equal(undefined, source.ActualValue);
        Assert.Equal("reason", reason.ParamName);
        Assert.Equal(
            "baseState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationReconciliation(null!, state, NavigationReconciliationSource.HostBack)).ParamName);
        Assert.Equal(
            "targetState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationReconciliation(state, null!, NavigationReconciliationSource.HostBack)).ParamName);
        Assert.Equal(
            "source",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new NavigationReconciliation(state, state, (NavigationReconciliationSource)(-1))).ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public void AReasonThatIsBlankIsRejected(string reason)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationReconciliation(
                Stack("home"), Stack("home"), NavigationReconciliationSource.HostBack, reason));

        Assert.Equal("reason", exception.ParamName);
        Assert.Equal(
            "The reason is empty or only white space. Pass null for a reconciliation with no reason. " +
            "(Parameter 'reason')",
            exception.Message);
    }

    // A reconciliation is compared by reference, and prints nothing it holds.
    [Fact]
    public void AReconciliationIsComparedByReferenceAndPrintsOnlyItsTypeName()
    {
        NavigationState before = Stack(Secret);
        NavigationState after = Stack("home");
        var first = new NavigationReconciliation(before, after, NavigationReconciliationSource.HostBack, Secret);
        var second = new NavigationReconciliation(before, after, NavigationReconciliationSource.HostBack, Secret);

        Assert.NotEqual(first, second);
        Assert.True(first.Equals(first));
        Assert.Equal("AdamE.AppNav.Presentation.NavigationReconciliation", first.ToString());
    }

    // The messages of the exceptions the constructors raise contain no part of a state and nothing of the reason.
    [Fact]
    public void TheMessagesOfTheConstructorsContainNoPartOfAReconciliation()
    {
        NavigationState state = Stack(Secret);

        ArgumentOutOfRangeException source = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationReconciliation(state, state, (NavigationReconciliationSource)99, Secret));
        ArgumentNullException target = Assert.Throws<ArgumentNullException>(
            () => new NavigationReconciliation(state, null!, NavigationReconciliationSource.HostBack, Secret));
        ArgumentNullException before = Assert.Throws<ArgumentNullException>(
            () => new NavigationReconciliation(null!, state, NavigationReconciliationSource.HostBack, Secret));
        ArgumentException reason = Assert.Throws<ArgumentException>(
            () => new NavigationReconciliation(state, state, NavigationReconciliationSource.HostBack, " "));

        Assert.DoesNotContain(Secret, source.Message, StringComparison.Ordinal);
        Assert.Contains("99", source.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, target.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, before.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, reason.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EachRaiseGivesAllHandlersTheSameFreshArguments()
    {
        var presenter = new ReportingPresenter();
        var reconciliation = new NavigationReconciliation(
            Stack("home", "item-1"), Stack("home"), NavigationReconciliationSource.HostBack);
        List<NavigationReconciliationRequestedEventArgs> received = [];
        EventHandler<NavigationReconciliationRequestedEventArgs> handler = (sender, arguments) =>
        {
            Assert.Same(presenter, sender);
            Assert.Same(reconciliation, arguments.Reconciliation);
            Assert.False(arguments.HandlersCompleted.IsCompleted);
            received.Add(arguments);
        };
        handler += (_, arguments) => Assert.Same(received[^1], arguments);

        NavigationReconciliationRequestedEventArgs.Raise(presenter, handler, reconciliation);
        NavigationReconciliationRequestedEventArgs.Raise(presenter, handler, reconciliation);

        Assert.Equal(2, received.Count);
        Assert.NotSame(received[0], received[1]);
        Assert.All(received, arguments => Assert.True(arguments.HandlersCompleted.IsCompletedSuccessfully));
    }

    [Fact]
    public void RaiseChecksTheSenderAndReconciliationEvenWithoutListeners()
    {
        var presenter = new ReportingPresenter();
        presenter.Report();

        Assert.Equal("sender", Assert.Throws<ArgumentNullException>(
            () => NavigationReconciliationRequestedEventArgs.Raise(null!, null, null!)).ParamName);
        Assert.Equal("reconciliation", Assert.Throws<ArgumentNullException>(
            () => NavigationReconciliationRequestedEventArgs.Raise(presenter, null, null!)).ParamName);
    }

    private static NavigationState Stack(params string[] ids)
    {
        return new NavigationState(
        [
            new WindowNode(
                $"window-{ids[0]}",
                new StackNode($"stack-{ids[0]}", ids.Select(id => new RouteEntry(id, new PageRoute(id))))),
        ]);
    }

    private sealed record PageRoute(string Name) : AppRoute;
}
