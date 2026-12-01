using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using Xunit;

namespace AdamE.AppNav.Tests.Policies;

public sealed class NavigationAccessDecisionTests
{
    private const string Secret = "secret-7f3a";

    private static readonly RouteMetadataKey<string> ReturnTo = new("return-to");

    [Fact]
    public void AllowIsAllowedAndNamesNothing()
    {
        NavigationAccessDecision decision = NavigationAccessDecision.Allow();

        Assert.True(decision.IsAllowed);
        Assert.False(decision.DefersRequest);
        Assert.Null(decision.RedirectRoute);
        Assert.Null(decision.RedirectMetadata);
        Assert.Null(decision.RedirectDisposition);
    }

    [Fact]
    public void AllowReturnsTheSameDecisionEveryTime()
    {
        Assert.Same(NavigationAccessDecision.Allow(), NavigationAccessDecision.Allow());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARedirectWithOnlyARouteHasNoMetadataAndKeepsTheDisposition(bool defers)
    {
        SignInRoute route = new("a");

        NavigationAccessDecision decision = Make(defers, route);

        Assert.False(decision.IsAllowed);
        Assert.Equal(defers, decision.DefersRequest);
        Assert.Same(route, decision.RedirectRoute);
        Assert.Same(RouteMetadata.Empty, decision.RedirectMetadata);
        Assert.Null(decision.RedirectDisposition);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARedirectKeepsTheMetadataAndTheDispositionItIsGiven(bool defers)
    {
        SignInRoute route = new("a");
        RouteMetadata metadata = RouteMetadata.Empty.With(ReturnTo, "account");

        NavigationAccessDecision decision = Make(defers, route, metadata, RouterNavigationDisposition.Canonical);

        Assert.False(decision.IsAllowed);
        Assert.Equal(defers, decision.DefersRequest);
        Assert.Same(route, decision.RedirectRoute);
        Assert.Same(metadata, decision.RedirectMetadata);
        Assert.Equal(RouterNavigationDisposition.Canonical, decision.RedirectDisposition);
    }

    [Theory]
    [InlineData(false, RouterNavigationDisposition.Auto)]
    [InlineData(false, RouterNavigationDisposition.Contextual)]
    [InlineData(false, RouterNavigationDisposition.Canonical)]
    [InlineData(false, RouterNavigationDisposition.ReplaceCurrent)]
    [InlineData(true, RouterNavigationDisposition.Auto)]
    [InlineData(true, RouterNavigationDisposition.Contextual)]
    [InlineData(true, RouterNavigationDisposition.Canonical)]
    [InlineData(true, RouterNavigationDisposition.ReplaceCurrent)]
    public void ARedirectCanNameEveryDisposition(bool defers, RouterNavigationDisposition disposition)
    {
        NavigationAccessDecision decision = Make(defers, new SignInRoute("a"), null, disposition);

        // Auto is a disposition that was named, not the lack of one.
        Assert.Equal(disposition, decision.RedirectDisposition);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARedirectWithoutARouteThrows(bool defers)
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => Make(defers, null!, RouteMetadata.Empty, RouterNavigationDisposition.Canonical));

        Assert.Equal("route", exception.ParamName);
    }

    [Theory]
    [InlineData(false, -1)]
    [InlineData(false, 4)]
    [InlineData(true, -1)]
    [InlineData(true, 4)]
    public void ARedirectWithADispositionThatIsNoneThrowsAndGivesTheNumber(bool defers, int number)
    {
        RouteMetadata metadata = RouteMetadata.Empty.With(ReturnTo, Secret);

        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => Make(defers, new SignInRoute(Secret), metadata, (RouterNavigationDisposition)number));

        Assert.Equal("disposition", exception.ParamName);
        Assert.Equal((RouterNavigationDisposition)number, exception.ActualValue);
        Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
    }

    // The route is checked before the disposition.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRouteIsCheckedBeforeTheDisposition(bool defers)
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => Make(defers, null!, null, (RouterNavigationDisposition)99));

        Assert.Equal("route", exception.ParamName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DecisionsAreComparedByReference(bool defers)
    {
        SignInRoute route = new("a");
        NavigationAccessDecision one = Make(defers, route, RouteMetadata.Empty);
        NavigationAccessDecision other = Make(defers, route, RouteMetadata.Empty);

        Assert.NotSame(one, other);
        Assert.False(one.Equals(other));
        Assert.True(one.Equals(one));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToStringShowsNothingOfWhatTheDecisionHolds(bool defers)
    {
        NavigationAccessDecision decision = Make(
            defers, new SignInRoute(Secret), RouteMetadata.Empty.With(ReturnTo, Secret), null);

        Assert.Equal("AdamE.AppNav.Policies.NavigationAccessDecision", decision.ToString());
        Assert.Equal("AdamE.AppNav.Policies.NavigationAccessDecision", NavigationAccessDecision.Allow().ToString());
    }

    // Making a decision asks nothing of the route or of the values of the metadata.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MakingADecisionCallsNoCodeOfTheApp(bool defers)
    {
        var key = new RouteMetadataKey<ThrowingValue>("value");
        ThrowingRoute route = new();
        RouteMetadata metadata = RouteMetadata.Empty.With(key, new ThrowingValue());

        NavigationAccessDecision decision = Make(defers, route, metadata, RouterNavigationDisposition.Contextual);

        Assert.Same(route, decision.RedirectRoute);
        Assert.Same(metadata, decision.RedirectMetadata);
    }

    private static NavigationAccessDecision Make(
        bool defers,
        AppRoute route,
        RouteMetadata? metadata = null,
        RouterNavigationDisposition? disposition = null)
    {
        return defers
            ? NavigationAccessDecision.DeferAndRedirect(route, metadata, disposition)
            : NavigationAccessDecision.Redirect(route, metadata, disposition);
    }

    private sealed record SignInRoute(string Hint) : AppRoute;

    private sealed class ThrowingValue
    {
        public override bool Equals(object? obj)
        {
            throw new InvalidOperationException("Equals was called.");
        }

        public override int GetHashCode()
        {
            throw new InvalidOperationException("GetHashCode was called.");
        }

        public override string ToString()
        {
            throw new InvalidOperationException("ToString was called.");
        }
    }

    private sealed record ThrowingRoute : AppRoute
    {
        public bool Equals(ThrowingRoute? other)
        {
            throw new InvalidOperationException("Equals was called.");
        }

        public override int GetHashCode()
        {
            throw new InvalidOperationException("GetHashCode was called.");
        }

        public override string ToString()
        {
            throw new InvalidOperationException("ToString was called.");
        }
    }
}
