using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Policies;

public sealed class NavigationRequestPolicyContextTests
{
    // A value that no message or text of a context must repeat.
    private const string Secret = "s3cret-value";

    // A second one, for the part that is given beside the request, so that a message that quoted either is caught.
    private const string OtherSecret = "0ther-s3cret";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteMetadataKey<int> Step = new("step");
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
        ProductRoute route = new("42");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        RouterNavigationRequest request = RouteRequest(route, metadata);
        NavigationState state = State("home");

        NavigationRequestPolicyContext context = new(request, route, metadata, state, "operation-1");

        Assert.Same(request, context.Request);
        Assert.Same(route, context.Route);
        Assert.Same(metadata, context.Metadata);
        Assert.Same(state, context.CurrentState);
        Assert.Equal("operation-1", context.OperationId);
    }

    // For a request made for a URI, the route is the one the URI matched, which is not compared with anything, and
    // the metadata is what the request carried together with what the match read.
    [Fact]
    public void ForAUriRequestTheRouteAndTheMetadataAreWhatItResolvedTo()
    {
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("/products/42?step=2", UriKind.Relative),
            NavigationRequestSource.AppLink,
            RouteMetadata.Empty.With(Campaign, "spring"),
            timestamp: Noon);
        ProductRoute route = new("42");
        RouteMetadata resolved = request.Metadata.With(Step, 2);

        NavigationRequestPolicyContext context = new(request, route, resolved, NavigationState.Empty, "operation-1");

        Assert.Null(context.Request.Route);
        Assert.Same(route, context.Route);
        Assert.Same(resolved, context.Metadata);
        Assert.Equal(2, context.Metadata.Count);
        Assert.Equal(1, context.Request.Metadata.Count);
    }

    // The state can be the one with no windows.
    [Fact]
    public void TheCurrentStateCanBeEmpty()
    {
        ProductRoute route = new("42");

        NavigationRequestPolicyContext context = new(
            RouteRequest(route, RouteMetadata.Empty),
            route,
            RouteMetadata.Empty,
            NavigationState.Empty,
            "operation-1");

        Assert.Same(NavigationState.Empty, context.CurrentState);
    }

    // For a request made for a route, an equal route and equal metadata are accepted, whether or not they are the
    // same instances, and the context keeps the ones it was given.
    [Fact]
    public void ForARouteRequestAnEqualRouteAndEqualMetadataAreAccepted()
    {
        RouterNavigationRequest request = RouteRequest(
            new ProductRoute("42"),
            RouteMetadata.Empty.With(Campaign, "spring"));
        ProductRoute route = new("42");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationRequestPolicyContext context = new(request, route, metadata, State("home"), "operation-1");

        Assert.NotSame(request.Route, context.Route);
        Assert.Same(route, context.Route);
        Assert.Same(metadata, context.Metadata);
    }

    // The message names neither the request's route nor the one given.
    [Fact]
    public void ForARouteRequestAnotherRouteThrows()
    {
        RouterNavigationRequest request = RouteRequest(new ProductRoute(Secret), RouteMetadata.Empty);

        ArgumentException[] thrown =
        [
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, new ProductRoute(OtherSecret), RouteMetadata.Empty, State("home"), "operation-1")),
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, new FileRoute(OtherSecret), RouteMetadata.Empty, State("home"), "operation-1")),
        ];

        Assert.All(thrown, exception =>
        {
            Assert.Equal("route", exception.ParamName);
            Assert.Equal(
                "The request was made for a route, and the route given is not equal to it. The route of a context " +
                "is the one its request resolved to, which for a request made for a route is that route. " +
                "(Parameter 'route')",
                exception.Message);
            Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(OtherSecret, exception.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(nameof(ProductRoute), exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(nameof(FileRoute), exception.Message, StringComparison.Ordinal);
        });
    }

    // The message names neither the request's metadata nor the one given, not even how many entries either has.
    [Fact]
    public void ForARouteRequestOtherMetadataThrows()
    {
        ProductRoute route = new("42");
        RouterNavigationRequest request = RouteRequest(route, RouteMetadata.Empty.With(Campaign, Secret));

        ArgumentException[] thrown =
        [
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty.With(Campaign, OtherSecret), State("home"), "operation-1")),
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty, State("home"), "operation-1")),
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, route, request.Metadata.With(Step, 777), State("home"), "operation-1")),
        ];

        Assert.All(thrown, exception =>
        {
            Assert.Equal("metadata", exception.ParamName);
            Assert.Equal(
                "The request was made for a route, and the metadata given is not equal to the request's. The " +
                "metadata of a context is what its request resolved to, which for a request made for a route is " +
                "the request's own. (Parameter 'metadata')",
                exception.Message);
            Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(OtherSecret, exception.ToString(), StringComparison.Ordinal);
        });
    }

    // For a request made for a URI, the metadata the request carried is kept: the metadata given has every entry of
    // it, with an equal value, and can have more, which the match read from the link.
    [Fact]
    public void ForAUriRequestMetadataWithEveryEntryOfTheRequestsIsAccepted()
    {
        RouterNavigationRequest request = UriRequest(RouteMetadata.Empty.With(Campaign, "spring"));
        ProductRoute route = new("42");
        RouteMetadata[] accepted =
        [
            request.Metadata,
            RouteMetadata.Empty.With(Campaign, "spring"),
            RouteMetadata.Empty.With(Step, 2).With(Campaign, "spring"),
        ];

        Assert.All(accepted, metadata =>
        {
            NavigationRequestPolicyContext context = new(request, route, metadata, NavigationState.Empty, "o");

            Assert.Same(metadata, context.Metadata);
        });

        // A request that carried nothing accepts anything the match read.
        NavigationRequestPolicyContext read = new(
            UriRequest(RouteMetadata.Empty), route, RouteMetadata.Empty.With(Step, 2), NavigationState.Empty, "o");
        Assert.Equal(1, read.Metadata.Count);
    }

    // Metadata that lost an entry of the request's, or has another value for one, as it would if a link's value had
    // been kept over the request's, is refused. The message is the same fixed text for each, so it names no key, no
    // value and no count.
    [Fact]
    public void ForAUriRequestMetadataThatLacksOrChangesAnEntryOfTheRequestsThrows()
    {
        RouterNavigationRequest request = UriRequest(RouteMetadata.Empty.With(Campaign, Secret).With(Step, 1));
        ProductRoute route = new("42");
        RouteMetadata[] refused =
        [
            RouteMetadata.Empty,
            RouteMetadata.Empty.With(Campaign, Secret),
            RouteMetadata.Empty.With(Step, 1),
            RouteMetadata.Empty.With(Campaign, OtherSecret).With(Step, 1),
            RouteMetadata.Empty.With(Campaign, Secret).With(Step, 2),
            RouteMetadata.Empty.With(new RouteMetadataKey<string>("step"), "1").With(Campaign, Secret),
        ];

        Assert.All(refused, metadata =>
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(
                () => new NavigationRequestPolicyContext(request, route, metadata, NavigationState.Empty, "o"));

            Assert.Equal("metadata", exception.ParamName);
            Assert.Equal(
                "The request was made for a URI, and the metadata given lacks an entry of the request's metadata, " +
                "or has another value for one. The metadata of a context is what the request carried together with " +
                "what the match read from the link, a value of the request kept over the link's for the same key. " +
                "(Parameter 'metadata')",
                exception.Message);
            Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(OtherSecret, exception.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("campaign", exception.Message, StringComparison.Ordinal);
        });
    }

    // For a request made for a URI, the route is whatever the match gave: nothing in the request says which.
    [Fact]
    public void ForAUriRequestAnyRouteIsAccepted()
    {
        RouterNavigationRequest request = UriRequest(RouteMetadata.Empty);

        Assert.IsType<ProductRoute>(new NavigationRequestPolicyContext(
            request, new ProductRoute("42"), RouteMetadata.Empty, NavigationState.Empty, "operation-1").Route);
        Assert.IsType<SettingsRoute>(new NavigationRequestPolicyContext(
            request, new SettingsRoute(), RouteMetadata.Empty, NavigationState.Empty, "operation-1").Route);
    }

    [Fact]
    public void ANullPartThrows()
    {
        ProductRoute route = new("42");
        RouterNavigationRequest request = RouteRequest(route, RouteMetadata.Empty);
        NavigationState state = State("home");

        Assert.Equal(
            "request",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                null!, route, RouteMetadata.Empty, state, "operation-1")).ParamName);
        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                request, null!, RouteMetadata.Empty, state, "operation-1")).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                request, route, null!, state, "operation-1")).ParamName);
        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty, null!, "operation-1")).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty, state, null!)).ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankTexts))]
    public void ABlankOperationIdThrows(string operationId)
    {
        ProductRoute route = new("42");

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
            RouteRequest(route, RouteMetadata.Empty), route, RouteMetadata.Empty, State("home"), operationId));

        Assert.Equal("operationId", exception.ParamName);
    }

    // The operation id is kept exactly as given: nothing is trimmed, cut or normalized.
    [Theory]
    [MemberData(nameof(KeptIds))]
    public void TheOperationIdIsKeptAsGiven(string operationId)
    {
        ProductRoute route = new("42");

        NavigationRequestPolicyContext context = new(
            RouteRequest(route, RouteMetadata.Empty), route, RouteMetadata.Empty, State("home"), operationId);

        Assert.Equal(operationId, context.OperationId, StringComparer.Ordinal);
        Assert.Equal(operationId.Length, context.OperationId.Length);
    }

    // The exception for a blank id is the same whichever blank id it was, so it does not quote the id, and the one
    // for a part that is null says nothing of an id that was given.
    [Fact]
    public void TheExceptionsContainNoPartOfTheOperationId()
    {
        ProductRoute route = new("42");
        RouterNavigationRequest request = RouteRequest(route, RouteMetadata.Empty);

        string[] blankMessages = [.. BlankTexts.Select(blank => Assert.Throws<ArgumentException>(
            () => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty, State("home"), blank.Data)).Message)];
        ArgumentNullException noState = Assert.Throws<ArgumentNullException>(
            () => new NavigationRequestPolicyContext(request, route, RouteMetadata.Empty, null!, Secret));

        Assert.Single(blankMessages.Distinct(StringComparer.Ordinal));
        Assert.DoesNotContain(Secret, noState.ToString(), StringComparison.Ordinal);
    }

    // The arguments are checked in order: the request, the route, the metadata, the current state, the operation id.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        ProductRoute route = new("42");
        RouterNavigationRequest request = RouteRequest(route, RouteMetadata.Empty);
        RouteMetadata otherMetadata = RouteMetadata.Empty.With(Campaign, "other");

        Assert.Equal(
            "request",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                null!, null!, null!, null!, " ")).ParamName);
        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                request, null!, null!, null!, " ")).ParamName);
        Assert.Equal(
            "route",
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, new ProductRoute("other"), null!, null!, " ")).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                request, route, null!, null!, " ")).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, route, otherMetadata, null!, " ")).ParamName);
        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(() => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty, null!, " ")).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty, State("home"), " ")).ParamName);
    }

    // A context is compared by reference: two made from the same parts are different contexts.
    [Fact]
    public void ContextsAreComparedByReference()
    {
        ProductRoute route = new("42");
        RouterNavigationRequest request = RouteRequest(route, RouteMetadata.Empty);
        NavigationState state = State("home");
        NavigationRequestPolicyContext left = new(request, route, RouteMetadata.Empty, state, "operation-1");
        NavigationRequestPolicyContext right = new(request, route, RouteMetadata.Empty, state, "operation-1");
        NavigationRequestPolicyContext same = left;

        Assert.False(left.Equals(right));
        Assert.True(left.Equals(same));
    }

    // The constructor compares the route given with the request's by the route's own equality, which is the app's
    // code. An exception it throws is not the context's: it leaves unchanged.
    [Fact]
    public void AnExceptionFromTheRoutesEqualityPropagatesUnchanged()
    {
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            new ThrowingRoute(), NavigationRequestSource.Test, timestamp: Noon);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => new NavigationRequestPolicyContext(
                request, new ThrowingRoute(), RouteMetadata.Empty, NavigationState.Empty, "operation-1"));

        Assert.Same(ThrowingRoute.Thrown, exception);
    }

    // It is the request's route that is asked whether it equals the one given, not the other way round: a route
    // given whose own equality throws is refused as any other route that is not the request's.
    [Fact]
    public void TheRequestsRouteIsTheOneAskedWhetherTheTwoAreEqual()
    {
        RouterNavigationRequest request = RouteRequest(new ProductRoute("42"), RouteMetadata.Empty);

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestPolicyContext(
                request, new ThrowingRoute(), RouteMetadata.Empty, NavigationState.Empty, "operation-1"));

        Assert.Equal("route", exception.ParamName);
    }

    // The same holds for the equality of a metadata value, whichever the request was made for. The two collections
    // are different instances, since a collection equals itself without asking its values.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnExceptionFromAMetadataValuesEqualityPropagatesUnchanged(bool forARoute)
    {
        var key = new RouteMetadataKey<ThrowingValue>("value");
        ProductRoute route = new("42");
        RouteMetadata carried = RouteMetadata.Empty.With(key, new ThrowingValue());
        RouterNavigationRequest request = forARoute ? RouteRequest(route, carried) : UriRequest(carried);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => new NavigationRequestPolicyContext(
                request,
                route,
                RouteMetadata.Empty.With(key, new ThrowingValue()),
                NavigationState.Empty,
                "operation-1"));

        Assert.Same(ThrowingValue.Thrown, exception);
    }

    // Metadata given as the same collection the request has is accepted without asking its values, so a value whose
    // equality throws does no harm there, whichever the request was made for.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRequestsOwnMetadataIsAcceptedWithoutAskingItsValues(bool forARoute)
    {
        var key = new RouteMetadataKey<ThrowingValue>("value");
        ProductRoute route = new("42");
        RouteMetadata carried = RouteMetadata.Empty.With(key, new ThrowingValue());
        RouterNavigationRequest request = forARoute ? RouteRequest(route, carried) : UriRequest(carried);

        NavigationRequestPolicyContext context = new(request, route, request.Metadata, NavigationState.Empty, "o");

        Assert.Same(carried, context.Metadata);
    }

    // Any other collection is compared entry by entry, and a value that both collections hold is asked: for a
    // request made for a URI, that is the usual case, the request's metadata with what the match read.
    [Fact]
    public void MetadataThatAddsToTheRequestsIsComparedByAskingTheValuesItShares()
    {
        var key = new RouteMetadataKey<ThrowingValue>("value");
        RouterNavigationRequest request = UriRequest(RouteMetadata.Empty.With(key, new ThrowingValue()));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => new NavigationRequestPolicyContext(
                request,
                new ProductRoute("42"),
                request.Metadata.With(Step, 2),
                NavigationState.Empty,
                "operation-1"));

        Assert.Same(ThrowingValue.Thrown, exception);
    }

    // A value is asked only where both collections have an entry for its key. For a request made for a route, a
    // collection with another number of entries is refused before any value is asked, even one that both hold; for a
    // request made for a URI, a collection that lacks the key of a value is refused without asking the value.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AValueIsNotAskedWhereTheCollectionsCannotMatch(bool forARoute)
    {
        var key = new RouteMetadataKey<ThrowingValue>("value");
        ProductRoute route = new("42");
        RouteMetadata carried = RouteMetadata.Empty.With(key, new ThrowingValue());
        RouterNavigationRequest request = forARoute ? RouteRequest(route, carried) : UriRequest(carried);
        RouteMetadata given = forARoute ? carried.With(Step, 2) : RouteMetadata.Empty.With(Step, 2);

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestPolicyContext(request, route, given, NavigationState.Empty, "operation-1"));

        Assert.Equal("metadata", exception.ParamName);
    }

    // The order holds for a request made for a URI as well: a route that is null is reported before metadata that is
    // null, and metadata that lacks an entry of the request's before a state that is null and an id that is blank.
    [Fact]
    public void TheArgumentsAreCheckedInOrderForAUriRequest()
    {
        RouterNavigationRequest request = UriRequest(RouteMetadata.Empty.With(Campaign, "spring"));
        ProductRoute route = new("42");

        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestPolicyContext(request, null!, null!, null!, " ")).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestPolicyContext(request, route, null!, null!, " ")).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentException>(
                () => new NavigationRequestPolicyContext(request, route, RouteMetadata.Empty, null!, " ")).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentException>(
                () => new NavigationRequestPolicyContext(
                    request, route, RouteMetadata.Empty, State("home"), " ")).ParamName);
        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationRequestPolicyContext(request, route, request.Metadata, null!, " ")).ParamName);
    }

    // Metadata that does not equal the request's is reported before an id that is blank, where the state is given.
    [Fact]
    public void AMetadataMismatchIsReportedBeforeABlankOperationId()
    {
        ProductRoute route = new("42");
        RouterNavigationRequest request = RouteRequest(route, RouteMetadata.Empty);

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty.With(Campaign, "other"), State("home"), " "));

        Assert.Equal("metadata", exception.ParamName);
    }

    // The request's route is asked even when the route given is the same instance, so a route whose equality throws
    // throws there too.
    [Fact]
    public void TheRequestsRouteIsAskedEvenAboutItself()
    {
        ThrowingRoute route = new();
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route, NavigationRequestSource.Test, timestamp: Noon);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => new NavigationRequestPolicyContext(
                request, route, RouteMetadata.Empty, NavigationState.Empty, "operation-1"));

        Assert.Same(ThrowingRoute.Thrown, exception);
    }

    [Fact]
    public void ToStringShowsNothingOfWhatTheContextHolds()
    {
        ProductRoute route = new(Secret);
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, Secret);

        NavigationRequestPolicyContext context = new(
            RouteRequest(route, metadata), route, metadata, State(Secret), Secret);

        Assert.Equal("AdamE.AppNav.Policies.NavigationRequestPolicyContext", context.ToString());
    }

    private static RouterNavigationRequest RouteRequest(AppRoute route, RouteMetadata metadata)
    {
        return RouterNavigationRequest.FromRoute(
            route,
            NavigationRequestSource.InAppCommand,
            metadata,
            timestamp: Noon);
    }

    // A state of one window whose root stack has one entry of the given id.
    private static NavigationState State(string entryId)
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry(entryId, new SettingsRoute())]))]);
    }

    private static RouterNavigationRequest UriRequest(RouteMetadata metadata)
    {
        return RouterNavigationRequest.FromUri(
            new Uri("/products/42", UriKind.Relative),
            NavigationRequestSource.AppLink,
            metadata,
            timestamp: Noon);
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

        // Hashing and printing throw exceptions of their own, so that a test that expects the one from Equals fails
        // when one of these is called in its place.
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
