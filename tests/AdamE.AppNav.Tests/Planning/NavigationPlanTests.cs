using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class NavigationPlanTests
{
    // A value that no message or text of a plan must repeat.
    private const string Secret = "s3cret-value";

    // Texts that are empty or only white space: a space, a tab, and a mix of a space, a tab, a line feed, a carriage
    // return, a no-break space and an em space.
    public static TheoryData<string> BlankTexts => new()
    {
        "",
        " ",
        "\t",
        " \t\n\r\u00A0\u2003",
    };

    [Fact]
    public void APlanForAStateIsANavigationWithNoFallbackAndNoReason()
    {
        NavigationState state = State("a");

        NavigationPlan plan = new(state);

        Assert.Same(state, plan.TargetState);
        Assert.Equal(NavigationPlanKind.Navigate, plan.Kind);
        Assert.False(plan.ContextualFallback);
        Assert.Null(plan.Reason);
    }

    [Theory]
    [InlineData(NavigationPlanKind.Navigate, false, null)]
    [InlineData(NavigationPlanKind.Navigate, true, null)]
    [InlineData(NavigationPlanKind.Navigate, true, "Canonical fallback")]
    [InlineData(NavigationPlanKind.Navigate, false, "Push")]
    [InlineData(NavigationPlanKind.Back, false, null)]
    [InlineData(NavigationPlanKind.Back, false, "Dismiss modal")]
    [InlineData(NavigationPlanKind.Reconcile, false, null)]
    [InlineData(NavigationPlanKind.Refresh, false, "Refresh")]
    public void APlanKeepsEveryPartGiven(NavigationPlanKind kind, bool contextualFallback, string? reason)
    {
        NavigationState state = State("a");

        NavigationPlan plan = new(state, kind, contextualFallback, reason);

        Assert.Same(state, plan.TargetState);
        Assert.Equal(kind, plan.Kind);
        Assert.Equal(contextualFallback, plan.ContextualFallback);
        Assert.Equal(reason, plan.Reason);
    }

    // The two constructors give the same plan for the same parts.
    [Fact]
    public void ThePlanOfTheShortConstructorEqualsOneMadeWithItsParts()
    {
        Assert.Equal(
            new NavigationPlan(State("a")),
            new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, null));
    }

    // A plan can lead to the state with no windows.
    [Fact]
    public void APlanCanHoldTheEmptyState()
    {
        Assert.Same(NavigationState.Empty, new NavigationPlan(NavigationState.Empty).TargetState);
    }

    // A plan can lead to the state the app is already in, when there is nothing to change: it is still a plan, and
    // its target state equals the current one. A refresh is always such a plan.
    [Theory]
    [InlineData(NavigationPlanKind.Navigate)]
    [InlineData(NavigationPlanKind.Refresh)]
    public void APlanCanLeadToTheStateTheAppIsAlreadyIn(NavigationPlanKind kind)
    {
        NavigationState current = State("a");

        NavigationPlan plan = new(current, kind, false, null);

        Assert.Same(current, plan.TargetState);
        Assert.Equal(State("a"), plan.TargetState);
    }

    // The reason is kept exactly as given: nothing is trimmed.
    [Theory]
    [InlineData(" Dismiss modal ")]
    [InlineData("Pop")]
    public void TheReasonIsKeptAsGiven(string reason)
    {
        Assert.Equal(reason, new NavigationPlan(State("a"), NavigationPlanKind.Back, false, reason).Reason);
    }

    [Fact]
    public void ANullTargetStateThrows()
    {
        Assert.Equal("targetState", Assert.Throws<ArgumentNullException>(() => new NavigationPlan(null!)).ParamName);
        Assert.Equal(
            "targetState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationPlan(null!, NavigationPlanKind.Back, false, null)).ParamName);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(int.MaxValue)]
    public void AKindThatIsNotAKindThrows(int value)
    {
        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationPlan(State("a"), (NavigationPlanKind)value, false, null));

        // The exception gives the number that was passed, which is no part of a plan.
        Assert.Equal("kind", exception.ParamName);
        Assert.Equal((NavigationPlanKind)value, exception.ActualValue);
        Assert.Contains(
            value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            exception.Message,
            StringComparison.Ordinal);
    }

    // A fallback is what a planner makes for a navigation request, so no other kind of plan can be one.
    [Theory]
    [InlineData(NavigationPlanKind.Back)]
    [InlineData(NavigationPlanKind.Reconcile)]
    [InlineData(NavigationPlanKind.Refresh)]
    public void OnlyANavigationCanBeAContextualFallback(NavigationPlanKind kind)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationPlan(State("a"), kind, true, null));

        Assert.Equal("contextualFallback", exception.ParamName);
        Assert.False(new NavigationPlan(State("a"), kind, false, null).ContextualFallback);
    }

    [Theory]
    [MemberData(nameof(BlankTexts))]
    public void ABlankReasonThrows(string reason)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, reason));

        Assert.Equal("reason", exception.ParamName);
    }

    // The arguments are checked in order: the target state, the kind, the fallback, the reason.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        var badKind = (NavigationPlanKind)99;

        Assert.Equal(
            "targetState",
            Assert.Throws<ArgumentNullException>(() => new NavigationPlan(null!, badKind, true, " ")).ParamName);
        Assert.Equal(
            "kind",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new NavigationPlan(State("a"), badKind, true, " ")).ParamName);
        Assert.Equal(
            "contextualFallback",
            Assert.Throws<ArgumentException>(
                () => new NavigationPlan(State("a"), NavigationPlanKind.Back, true, " ")).ParamName);
        Assert.Equal(
            "reason",
            Assert.Throws<ArgumentException>(
                () => new NavigationPlan(State("a"), NavigationPlanKind.Back, false, " ")).ParamName);
    }

    [Fact]
    public void PlansWithEveryPartEqualAreEqual()
    {
        NavigationPlan left = new(State("a"), NavigationPlanKind.Navigate, true, "Canonical fallback");
        NavigationPlan right = new(State("a"), NavigationPlanKind.Navigate, true, "Canonical fallback");

        Assert.NotSame(left, right);
        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    public static TheoryData<string, NavigationPlan> DifferentPlans => new()
    {
        { "another state", new NavigationPlan(State("b"), NavigationPlanKind.Navigate, false, "Push") },
        { "another kind", new NavigationPlan(State("a"), NavigationPlanKind.Back, false, "Push") },
        { "a reconciliation", new NavigationPlan(State("a"), NavigationPlanKind.Reconcile, false, "Push") },
        { "a refresh", new NavigationPlan(State("a"), NavigationPlanKind.Refresh, false, "Push") },
        { "a fallback", new NavigationPlan(State("a"), NavigationPlanKind.Navigate, true, "Push") },
        { "another reason", new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, "Replace") },
        { "a reason that differs in case", new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, "push") },
        { "no reason", new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, null) },

        // Reasons are compared ordinally, so text that a culture would call the same is different: a zero-width
        // joiner after the word, which culture-sensitive comparison ignores.
        {
            "a reason with a zero-width joiner",
            new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, "Push\u200D")
        },
    };

    // Two spellings of the same letter, one composed and one with a combining accent, are different reasons, since
    // reasons are compared ordinally. A culture-sensitive comparison would call them equal.
    [Fact]
    public void ReasonsAreComparedOrdinally()
    {
        NavigationPlan composed = new(State("a"), NavigationPlanKind.Navigate, false, "caf\u00E9");
        NavigationPlan combining = new(State("a"), NavigationPlanKind.Navigate, false, "cafe\u0301");

        Assert.Equal(0, string.Compare("caf\u00E9", "cafe\u0301", StringComparison.InvariantCulture));
        Assert.False(composed.Equals(combining));
        Assert.True(composed != combining);
        Assert.Equal(composed, new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, "caf\u00E9"));
    }

    [Theory]
    [MemberData(nameof(DifferentPlans))]
    public void PlansThatDifferAreNotEqual(string difference, NavigationPlan other)
    {
        NavigationPlan plan = new(State("a"), NavigationPlanKind.Navigate, false, "Push");

        Assert.False(plan.Equals(other), difference);
        Assert.False(other.Equals(plan), difference);
        Assert.False(plan.Equals((object)other), difference);
        Assert.False(plan == other, difference);
        Assert.True(plan != other, difference);
    }

    // Unequal plans may share a hash code, so this counts the distinct codes of plans that differ in one part rather
    // than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnEveryPart()
    {
        var byState = new HashSet<int>();
        var byReason = new HashSet<int>();
        var byKind = new HashSet<int>();
        var byFallback = new HashSet<int>();
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byState.Add(new NavigationPlan(State("e" + text)).GetHashCode());
            byReason.Add(new NavigationPlan(State("a"), NavigationPlanKind.Navigate, false, "r" + text).GetHashCode());

            // The kind has only four values and the fallback only two, so they are varied over ten different states:
            // a hash that ignored one of them would give the same code for every plan of a state, all ten times.
            NavigationState state = State("e" + text);
            HashSet<int> kinds =
            [
                .. Enum.GetValues<NavigationPlanKind>()
                    .Select(kind => new NavigationPlan(state, kind, false, null).GetHashCode()),
            ];
            if (kinds.Count > 1)
                byKind.Add(i);

            if (new NavigationPlan(state, NavigationPlanKind.Navigate, false, null).GetHashCode()
                != new NavigationPlan(state, NavigationPlanKind.Navigate, true, null).GetHashCode())
            {
                byFallback.Add(i);
            }
        }

        Assert.True(byState.Count > 1);
        Assert.True(byReason.Count > 1);
        Assert.NotEmpty(byKind);
        Assert.NotEmpty(byFallback);
    }

    [Fact]
    public void APlanEqualsItselfAndNotNullOrAnotherType()
    {
        NavigationPlan plan = new(State("a"));
        NavigationPlan same = plan;
        NavigationPlan? none = null;

        Assert.True(plan.Equals(same));
        Assert.True(plan == same);
        Assert.False(plan.Equals((NavigationPlan?)null));
        Assert.False(plan.Equals((object?)null));
        Assert.False(plan.Equals(plan.TargetState));
        Assert.True(none == null);
        Assert.False(none != null);
        Assert.False(plan == none);
        Assert.False(none == plan);
        Assert.True(plan != none);
    }

    // Comparing and hashing a plan runs the equality of the app's routes. An exception one of them throws is not the
    // plan's: it leaves unchanged.
    [Fact]
    public void AnExceptionFromARoutesEqualityPropagatesUnchanged()
    {
        NavigationPlan left = new(ThrowingState());
        NavigationPlan right = new(ThrowingState());

        Assert.Same(ThrowingRoute.Thrown, Assert.Throws<InvalidOperationException>(() => left.Equals(right)));
        Assert.Same(ThrowingRoute.Thrown, Assert.Throws<InvalidOperationException>(() => left.GetHashCode()));
    }

    // The same holds for the equality of a metadata value.
    [Fact]
    public void AnExceptionFromAMetadataValuesEqualityPropagatesUnchanged()
    {
        NavigationPlan left = new(StateWithMetadata(new ThrowingValue()));
        NavigationPlan right = new(StateWithMetadata(new ThrowingValue()));

        Assert.Same(ThrowingValue.Thrown, Assert.Throws<InvalidOperationException>(() => left.Equals(right)));
        Assert.Same(ThrowingValue.Thrown, Assert.Throws<InvalidOperationException>(() => left.GetHashCode()));
    }

    [Fact]
    public void ToStringShowsNothingOfWhatThePlanHolds()
    {
        NavigationPlan plan = new(State(Secret), NavigationPlanKind.Navigate, true, Secret);

        Assert.Equal("AdamE.AppNav.Planning.NavigationPlan", plan.ToString());
    }

    [Fact]
    public void NoMessageContainsTheReasonOrAnyPartOfTheState()
    {
        Exception[] thrown =
        [
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new NavigationPlan(State(Secret), (NavigationPlanKind)99, false, Secret)),
            Assert.Throws<ArgumentException>(
                () => new NavigationPlan(State(Secret), NavigationPlanKind.Back, true, Secret)),
            Assert.Throws<ArgumentException>(
                () => new NavigationPlan(State(Secret), NavigationPlanKind.Navigate, false, " ")),
            Assert.Throws<ArgumentNullException>(
                () => new NavigationPlan(null!, NavigationPlanKind.Navigate, false, Secret)),
        ];

        Assert.All(thrown, exception => Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal));
    }

    // The kinds of plan. What each means is for the layers that make and read plans; these pin the members, their
    // numbers, which never change once released, and the default.
    [Fact]
    public void TheKindsAreTheOnesDocumentedAndTheDefaultIsNavigate()
    {
        Assert.Equal(["Navigate", "Back", "Reconcile", "Refresh"], Enum.GetNames<NavigationPlanKind>());
        Assert.Equal(NavigationPlanKind.Navigate, default(NavigationPlanKind));
        Assert.Equal(0, (int)NavigationPlanKind.Navigate);
        Assert.Equal(1, (int)NavigationPlanKind.Back);
        Assert.Equal(2, (int)NavigationPlanKind.Reconcile);
        Assert.Equal(3, (int)NavigationPlanKind.Refresh);
    }

    // A state of one window whose root stack has one entry of the given id.
    private static NavigationState State(string entryId)
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry(entryId, new ProductRoute("42"))]))]);
    }

    private static NavigationState ThrowingState()
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry("a", new ThrowingRoute())]))]);
    }

    private static NavigationState StateWithMetadata(ThrowingValue value)
    {
        var key = new RouteMetadataKey<ThrowingValue>("value");
        RouteEntry entry = new("a", new ProductRoute("42"), RouteMetadata.Empty.With(key, value));
        return new NavigationState([new WindowNode("main", new StackNode("root", [entry]))]);
    }

    // A metadata value whose equality throws.
    private sealed class ThrowingValue
    {
        public static InvalidOperationException Thrown { get; } = new("quotes " + Secret);

        public override bool Equals(object? obj)
        {
            throw Thrown;
        }

        public override int GetHashCode()
        {
            throw Thrown;
        }
    }

    // A route whose equality throws.
    private sealed record ThrowingRoute : AppRoute
    {
        public static InvalidOperationException Thrown { get; } = new("quotes " + Secret);

        public bool Equals(ThrowingRoute? other)
        {
            throw Thrown;
        }

        public override int GetHashCode()
        {
            throw Thrown;
        }
    }
}
