using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Policies;

public sealed class NavigationRequestTransformContextTests
{
    // A value that no message or text of a context must repeat.
    private const string Secret = "s3cret-value";

    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    // Texts that are empty or only white space: a space, a tab, and a mix of a space, a tab, a line feed, a carriage
    // return, a no-break space and an em space.
    public static TheoryData<string> BlankTexts => new()
    {
        "",
        " ",
        "\t",
        " \t\n\r\u00A0\u2003",
    };

    // Ids that are kept as they are: one with white space around it, one of 32 characters, one of 500, and one
    // written with a combining accent, which a normalization would join to its letter.
    public static TheoryData<string> KeptIds => new()
    {
        " operation-1 ",
        "0f8fad5bd9cb469fa16570867728950e",
        new string('x', 500),
        "operation-e\u0301",
    };

    [Fact]
    public void AContextKeepsEveryPartGiven()
    {
        RouterNavigationRequest request = Request();
        NavigationState state = State();

        NavigationRequestTransformContext context = new(request, state, "operation-1");

        Assert.Same(request, context.Request);
        Assert.Same(state, context.CurrentState);
        Assert.Equal("operation-1", context.OperationId);
    }

    // The request can be for a URI or for a route, and the state can be the one with no windows.
    [Fact]
    public void TheRequestCanBeForARouteAndTheStateCanBeEmpty()
    {
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            new ProductRoute("42"), NavigationRequestSource.InAppCommand, timestamp: Noon);

        NavigationRequestTransformContext context = new(request, NavigationState.Empty, "operation-1");

        Assert.Same(request, context.Request);
        Assert.Null(context.CurrentState.ActiveWindow);
    }

    [Fact]
    public void ANullPartThrows()
    {
        RouterNavigationRequest request = Request();
        NavigationState state = State();

        Assert.Equal(
            "request",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestTransformContext(null!, state, "operation-1")).ParamName);
        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestTransformContext(request, null!, "operation-1")).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestTransformContext(request, state, null!)).ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankTexts))]
    public void ABlankOperationIdThrows(string operationId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestTransformContext(Request(), State(), operationId));

        Assert.Equal("operationId", exception.ParamName);
    }

    // The operation id is kept exactly as given: nothing is trimmed.
    [Theory]
    [MemberData(nameof(KeptIds))]
    public void TheOperationIdIsKeptAsGiven(string operationId)
    {
        NavigationRequestTransformContext context = new(Request(), State(), operationId);

        Assert.Equal(operationId, context.OperationId, StringComparer.Ordinal);
        Assert.Equal(operationId.Length, context.OperationId.Length);
    }

    // The exceptions contain no part of the context. One for a part that is null says nothing of the parts that were
    // given, whichever part is null, and the one for a blank id is the same whichever blank id it was, so it does not
    // quote the id.
    [Fact]
    public void TheExceptionsContainNoPartOfTheContext()
    {
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("/products/" + Secret, UriKind.Relative), NavigationRequestSource.AppLink, timestamp: Noon);
        NavigationState state = new(
            [new WindowNode(Secret, new StackNode("root", [new RouteEntry("home", new ProductRoute(Secret))]))]);

        Exception[] exceptions =
        [
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestTransformContext(null!, state, Secret)),
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestTransformContext(request, null!, Secret)),
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestTransformContext(request, state, null!)),
            Assert.Throws<ArgumentException>(() => new NavigationRequestTransformContext(request, state, " ")),
        ];

        Assert.All(
            exceptions,
            exception => Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal));
        string[] blankMessages = [.. BlankTexts.Select(blank => Assert.Throws<ArgumentException>(
            () => new NavigationRequestTransformContext(request, state, blank.Data)).Message)];
        Assert.Single(blankMessages.Distinct(StringComparer.Ordinal));
    }

    // The arguments are checked in order: the request, the current state, the operation id.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        RouterNavigationRequest request = Request();

        Assert.Equal(
            "request",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestTransformContext(null!, null!, " ")).ParamName);
        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestTransformContext(request, null!, " ")).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentException>(
                () => new NavigationRequestTransformContext(request, State(), " ")).ParamName);
    }

    // A context is compared by reference: two made from the same parts are different contexts.
    [Fact]
    public void ContextsAreComparedByReference()
    {
        RouterNavigationRequest request = Request();
        NavigationState state = State();
        NavigationRequestTransformContext left = new(request, state, "operation-1");
        NavigationRequestTransformContext right = new(request, state, "operation-1");
        NavigationRequestTransformContext same = left;

        Assert.False(left.Equals(right));
        Assert.True(left.Equals(same));
    }

    [Fact]
    public void ToStringShowsNothingOfWhatTheContextHolds()
    {
        NavigationRequestTransformContext context = new(Request(), State(), "operation-1");

        Assert.Equal("AdamE.AppNav.Policies.NavigationRequestTransformContext", context.ToString());
    }

    // The constructor calls no code of the app: a request and a state whose routes and metadata values throw when
    // they are compared, hashed or printed are taken as they are.
    [Fact]
    public void TheConstructorCallsNoCodeOfTheApp()
    {
        var key = new RouteMetadataKey<Throwing>("value");
        RouteMetadata metadata = RouteMetadata.Empty.With(key, new Throwing());
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            new ThrowingRoute(), NavigationRequestSource.Test, metadata, timestamp: Noon);
        NavigationState state = new(
            [new WindowNode("main", new StackNode("root", [new RouteEntry("home", new ThrowingRoute(), metadata)]))]);

        NavigationRequestTransformContext context = new(request, state, "operation-1");

        Assert.Same(request, context.Request);
        Assert.Same(state, context.CurrentState);
    }

    private static RouterNavigationRequest Request()
    {
        return RouterNavigationRequest.FromUri(
            new Uri("/products/42", UriKind.Relative), NavigationRequestSource.AppLink, timestamp: Noon);
    }

    private static NavigationState State()
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry("home", new SettingsRoute())]))]);
    }

    private sealed class Throwing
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
