using AdamE.AppNav.Requests;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Requests;

public sealed class RouterNavigationRequestTests
{
    // A value that no message or text of a request must repeat.
    private const string Secret = "s3cret-value";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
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

    [Fact]
    public void ARequestForARouteHasTheRouteAndNoUri()
    {
        ProductRoute route = new("42");

        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route,
            NavigationRequestSource.InAppCommand);

        Assert.Same(route, request.Route);
        Assert.Null(request.Uri);
        Assert.Equal(NavigationRequestSource.InAppCommand, request.Source);
        Assert.Equal(RouterNavigationDisposition.Auto, request.Disposition);
        Assert.Equal(RouteMetadata.Empty, request.Metadata);
        Assert.Null(request.WindowId);
        Assert.Null(request.Provenance);
    }

    [Theory]
    [InlineData("https://example.com/products/42?campaign=spring", UriKind.Absolute)]
    [InlineData("/products/42", UriKind.Relative)]
    public void ARequestForAUriHasTheUriAndNoRoute(string text, UriKind kind)
    {
        Uri uri = new(text, kind);

        RouterNavigationRequest request = RouterNavigationRequest.FromUri(uri, NavigationRequestSource.AppLink);

        Assert.Same(uri, request.Uri);
        Assert.Null(request.Route);
        Assert.Equal(NavigationRequestSource.AppLink, request.Source);
        Assert.Equal(RouterNavigationDisposition.Auto, request.Disposition);
        Assert.Equal(RouteMetadata.Empty, request.Metadata);
    }

    [Fact]
    public void ARequestForARouteRequestHasItsRouteAndItsMetadata()
    {
        ProductRoute route = new("42");
        AppRouteRequest routeRequest = new AppRouteRequest(route).WithMetadata(Campaign, "spring");

        RouterNavigationRequest request = RouterNavigationRequest.FromRouteRequest(
            routeRequest,
            NavigationRequestSource.Push);

        Assert.Same(route, request.Route);
        Assert.Null(request.Uri);
        Assert.Same(routeRequest.Metadata, request.Metadata);
        Assert.Equal(NavigationRequestSource.Push, request.Source);
    }

    [Fact]
    public void ARequestKeepsEveryPartGiven()
    {
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        NavigationRequestProvenance provenance = new(provider: "branch");
        Uri uri = new("https://example.com/products/42");

        RouterNavigationRequest fromUri = RouterNavigationRequest.FromUri(
            uri,
            NavigationRequestSource.QrCode,
            metadata,
            RouterNavigationDisposition.Canonical,
            "second",
            provenance,
            Noon);
        RouterNavigationRequest fromRoute = RouterNavigationRequest.FromRoute(
            new ProductRoute("42"),
            NavigationRequestSource.Test,
            metadata,
            RouterNavigationDisposition.ReplaceCurrent,
            "second",
            provenance,
            Noon);
        RouterNavigationRequest fromRouteRequest = RouterNavigationRequest.FromRouteRequest(
            new AppRouteRequest(new ProductRoute("42"), metadata),
            NavigationRequestSource.Unknown,
            RouterNavigationDisposition.Contextual,
            "second",
            provenance,
            Noon);

        foreach (RouterNavigationRequest request in new[] { fromUri, fromRoute, fromRouteRequest })
        {
            Assert.Same(metadata, request.Metadata);
            Assert.Equal("second", request.WindowId);
            Assert.Same(provenance, request.Provenance);
            Assert.Equal(Noon, request.Timestamp);
        }

        Assert.Equal(NavigationRequestSource.QrCode, fromUri.Source);
        Assert.Equal(RouterNavigationDisposition.Canonical, fromUri.Disposition);
        Assert.Equal(NavigationRequestSource.Test, fromRoute.Source);
        Assert.Equal(RouterNavigationDisposition.ReplaceCurrent, fromRoute.Disposition);
        Assert.Equal(NavigationRequestSource.Unknown, fromRouteRequest.Source);
        Assert.Equal(RouterNavigationDisposition.Contextual, fromRouteRequest.Disposition);
    }

    // The time is kept as given, with its offset, so a request read back from storage is the one that was stored.
    [Fact]
    public void TheTimeGivenIsKeptWithItsOffset()
    {
        DateTimeOffset time = new(2026, 3, 14, 9, 30, 0, TimeSpan.FromHours(-5));

        RouterNavigationRequest request = Route(timestamp: time);

        Assert.Equal(time, request.Timestamp);
        Assert.Equal(TimeSpan.FromHours(-5), request.Timestamp.Offset);
    }

    // With no time given, the request is stamped with the time it was made, in UTC.
    [Fact]
    public void WithNoTimeGivenTheRequestIsStampedWithNow()
    {
        DateTimeOffset before = DateTimeOffset.UtcNow;

        RouterNavigationRequest[] requests =
        [
            RouterNavigationRequest.FromRoute(new ProductRoute("42"), NavigationRequestSource.Test),
            RouterNavigationRequest.FromUri(new Uri("/a", UriKind.Relative), NavigationRequestSource.Test),
            RouterNavigationRequest.FromRouteRequest(
                new AppRouteRequest(new ProductRoute("42")),
                NavigationRequestSource.Test),
        ];

        DateTimeOffset after = DateTimeOffset.UtcNow;
        Assert.All(requests, request =>
        {
            Assert.InRange(request.Timestamp, before, after);
            Assert.Equal(TimeSpan.Zero, request.Timestamp.Offset);
        });
    }

    [Fact]
    public void ANullTargetThrows()
    {
        Assert.Equal(
            "uri",
            Assert.Throws<ArgumentNullException>(
                () => RouterNavigationRequest.FromUri(null!, NavigationRequestSource.Test)).ParamName);
        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(
                () => RouterNavigationRequest.FromRoute(null!, NavigationRequestSource.Test)).ParamName);
        Assert.Equal(
            "routeRequest",
            Assert.Throws<ArgumentNullException>(
                () => RouterNavigationRequest.FromRouteRequest(null!, NavigationRequestSource.Test)).ParamName);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(8)]
    [InlineData(int.MaxValue)]
    public void ASourceThatIsNotASourceThrows(int value)
    {
        var source = (NavigationRequestSource)value;

        Assert.Equal(
            "source",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => RouterNavigationRequest.FromRoute(new ProductRoute("42"), source)).ParamName);
        Assert.Equal(
            "source",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => RouterNavigationRequest.FromUri(new Uri("/a", UriKind.Relative), source)).ParamName);
        Assert.Equal(
            "source",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => RouterNavigationRequest.FromRouteRequest(
                    new AppRouteRequest(new ProductRoute("42")),
                    source)).ParamName);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void ADispositionThatIsNotADispositionThrows(int value)
    {
        var disposition = (RouterNavigationDisposition)value;

        Assert.Equal(
            "disposition",
            Assert.Throws<ArgumentOutOfRangeException>(() => Route(disposition: disposition)).ParamName);
        Assert.Equal(
            "disposition",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => Route().WithDisposition(disposition)).ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankTexts))]
    public void ABlankWindowIdThrows(string windowId)
    {
        ArgumentException created = Assert.Throws<ArgumentException>(() => Route(windowId: windowId));
        ArgumentException copied = Assert.Throws<ArgumentException>(() => Route().WithWindowId(windowId));

        Assert.Equal("windowId", created.ParamName);
        Assert.Equal("windowId", copied.ParamName);
    }

    // The target is checked first, then the source, the disposition and the window id.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        var badSource = (NavigationRequestSource)99;
        var badDisposition = (RouterNavigationDisposition)99;

        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(
                () => RouterNavigationRequest.FromRoute(null!, badSource, null, badDisposition, " ")).ParamName);
        Assert.Equal(
            "source",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => RouterNavigationRequest.FromRoute(
                    new ProductRoute("42"), badSource, null, badDisposition, " ")).ParamName);
        Assert.Equal(
            "disposition",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => RouterNavigationRequest.FromRoute(
                    new ProductRoute("42"), NavigationRequestSource.Test, null, badDisposition, " ")).ParamName);
    }

    // Every source and every disposition can be given, the router's own sources included.
    [Fact]
    public void EverySourceAndDispositionIsAccepted()
    {
        foreach (NavigationRequestSource source in Enum.GetValues<NavigationRequestSource>())
        {
            foreach (RouterNavigationDisposition disposition in Enum.GetValues<RouterNavigationDisposition>())
            {
                RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
                    new ProductRoute("42"), source, disposition: disposition);

                Assert.Equal(source, request.Source);
                Assert.Equal(disposition, request.Disposition);
            }
        }
    }

    [Fact]
    public void ANewTargetReplacesTheUriOrTheRouteAndKeepsEverythingElse()
    {
        RouterNavigationRequest request = Full();
        Uri uri = new("/other", UriKind.Relative);
        SettingsRoute route = new();

        RouterNavigationRequest toUri = request.WithTarget(uri);
        RouterNavigationRequest toRoute = toUri.WithTarget(route);

        Assert.Same(uri, toUri.Uri);
        Assert.Null(toUri.Route);
        Assert.Same(route, toRoute.Route);
        Assert.Null(toRoute.Uri);
        foreach (RouterNavigationRequest copy in new[] { toUri, toRoute })
        {
            Assert.Same(request.Metadata, copy.Metadata);
            Assert.Equal(request.Source, copy.Source);
            Assert.Equal(request.Disposition, copy.Disposition);
            Assert.Equal(request.WindowId, copy.WindowId);
            Assert.Same(request.Provenance, copy.Provenance);
            Assert.Equal(request.Timestamp, copy.Timestamp);
        }

        Assert.NotNull(request.Route);
        Assert.Null(request.Uri);
        Assert.Equal("uri", Assert.Throws<ArgumentNullException>(() => request.WithTarget((Uri)null!)).ParamName);
        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(() => request.WithTarget((AppRoute)null!)).ParamName);
    }

    [Fact]
    public void OtherMetadataReplacesTheMetadataAndKeepsEverythingElse()
    {
        RouterNavigationRequest request = Full();
        RouteMetadata other = RouteMetadata.Empty.With(Campaign, "autumn");

        RouterNavigationRequest copy = request.WithMetadata(other);

        Assert.Same(other, copy.Metadata);
        Assert.Equal(request.WithMetadata(request.Metadata), request);
        Assert.Equal(copy.WithMetadata(request.Metadata), request);
        Assert.True(request.Metadata.TryGet(Campaign, out string? kept));
        Assert.Equal("spring", kept);
        Assert.Equal("metadata", Assert.Throws<ArgumentNullException>(() => request.WithMetadata(null!)).ParamName);
    }

    [Fact]
    public void AnotherDispositionOrWindowReplacesOnlyThat()
    {
        RouterNavigationRequest request = Full();

        RouterNavigationRequest disposed = request.WithDisposition(RouterNavigationDisposition.ReplaceCurrent);
        RouterNavigationRequest windowed = request.WithWindowId("third");
        RouterNavigationRequest active = request.WithWindowId(null);

        Assert.Equal(RouterNavigationDisposition.ReplaceCurrent, disposed.Disposition);
        Assert.Equal(request, disposed.WithDisposition(request.Disposition));
        Assert.Equal("third", windowed.WindowId);
        Assert.Null(active.WindowId);
        Assert.Equal(request, active.WithWindowId(request.WindowId));
        Assert.Equal(RouterNavigationDisposition.Canonical, request.Disposition);
        Assert.Equal("second", request.WindowId);
    }

    [Fact]
    public void RequestsWithEveryPartEqualAreEqual()
    {
        RouterNavigationRequest left = Full();
        RouterNavigationRequest right = Full();

        Assert.NotSame(left, right);
        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.True(left.IsEquivalentTo(right));
    }

    // The same request made at another time is not equal, but is equivalent.
    [Fact]
    public void RequestsThatDifferOnlyInTimeAreEquivalentButNotEqual()
    {
        RouterNavigationRequest left = Full();
        RouterNavigationRequest right = Full(timestamp: Noon.AddMinutes(5));
        IEqualityComparer<RouterNavigationRequest> comparer = RouterNavigationRequest.EquivalenceComparer;

        Assert.False(left.Equals(right));
        Assert.True(left != right);
        Assert.True(left.IsEquivalentTo(right));
        Assert.True(right.IsEquivalentTo(left));
        Assert.True(comparer.Equals(left, right));
        Assert.Equal(comparer.GetHashCode(left), comparer.GetHashCode(right));
    }

    // The same instant written with another offset is the same time.
    [Fact]
    public void TheSameInstantWithAnotherOffsetIsEqual()
    {
        RouterNavigationRequest left = Full(timestamp: Noon);
        RouterNavigationRequest right = Full(timestamp: Noon.ToOffset(TimeSpan.FromHours(3)));

        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    public static TheoryData<string, RouterNavigationRequest> DifferentRequests => new()
    {
        { "another route", Full().WithTarget(new ProductRoute("43")) },
        { "a route of another type", Full().WithTarget(new SettingsRoute()) },
        { "a URI for a route", Full().WithTarget(new Uri("/products/42", UriKind.Relative)) },
        { "other metadata", Full().WithMetadata(RouteMetadata.Empty.With(Campaign, "autumn")) },
        { "no metadata", Full().WithMetadata(RouteMetadata.Empty) },
        { "another source", Full(source: NavigationRequestSource.Push) },
        { "another disposition", Full().WithDisposition(RouterNavigationDisposition.Contextual) },
        { "another window", Full().WithWindowId("third") },
        { "a window that differs in case", Full().WithWindowId("Second") },
        { "the active window", Full().WithWindowId(null) },
        { "another provenance", Full(provenance: new NavigationRequestProvenance(provider: "other")) },
        { "no provenance", Full(provenance: null, withProvenance: false) },
    };

    // A difference in any part but the time makes two requests neither equal nor equivalent.
    [Theory]
    [MemberData(nameof(DifferentRequests))]
    public void RequestsThatDifferAreNeitherEqualNorEquivalent(string difference, RouterNavigationRequest other)
    {
        RouterNavigationRequest request = Full();
        IEqualityComparer<RouterNavigationRequest> comparer = RouterNavigationRequest.EquivalenceComparer;

        Assert.False(request.Equals(other), difference);
        Assert.False(other.Equals(request), difference);
        Assert.False(request == other, difference);
        Assert.True(request != other, difference);
        Assert.False(request.IsEquivalentTo(other), difference);
        Assert.False(other.IsEquivalentTo(request), difference);
        Assert.False(comparer.Equals(request, other), difference);
    }

    // A request records a link as it was given, so its URI is compared by its text. System.Uri would call each of
    // these pairs equal.
    [Theory]
    [InlineData("https://example.com/p#a", "https://example.com/p#b")]
    [InlineData("https://alice@example.com/p", "https://bob@example.com/p")]
    [InlineData("https://example.com/p", "https://EXAMPLE.com/p")]
    public void UrisThatDifferInTextAreDifferentAlthoughSystemUriCallsThemEqual(string first, string second)
    {
        Assert.Equal(new Uri(first), new Uri(second));
        RouterNavigationRequest left = Full().WithTarget(new Uri(first));
        RouterNavigationRequest right = Full().WithTarget(new Uri(second));

        Assert.NotEqual(left, right);
        Assert.False(left.IsEquivalentTo(right));
    }

    [Theory]
    [InlineData("https://example.com/p?x=1#a", UriKind.Absolute)]
    [InlineData("/p?x=1#a", UriKind.Relative)]
    public void UrisMadeFromTheSameTextAreEqual(string text, UriKind kind)
    {
        RouterNavigationRequest left = Full().WithTarget(new Uri(text, kind));
        RouterNavigationRequest right = Full().WithTarget(new Uri(text, kind));

        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    // The same text can make an absolute URI and a relative one: on Unix-like platforms '/p' with no kind is an
    // implicit file URI. They are different targets.
    [Fact]
    public void AnAbsoluteAndARelativeUriMadeFromTheSameTextAreDifferent()
    {
        const string Text = "/p";
        if (!Uri.TryCreate(Text, UriKind.Absolute, out Uri? absolute))
            Assert.Skip("On this platform a string that starts with '/' is not an absolute URI.");

        RouterNavigationRequest left = Full().WithTarget(absolute);
        RouterNavigationRequest right = Full().WithTarget(new Uri(Text, UriKind.Relative));

        Assert.NotEqual(left, right);
        Assert.False(left.IsEquivalentTo(right));
    }

    // Unequal requests may share a hash code, so this counts the distinct codes of ten that differ in one part rather
    // than requiring any two to differ. The equivalence hash leaves the time out and follows every other part.
    [Fact]
    public void TheHashCodesDependOnEveryPart()
    {
        IEqualityComparer<RouterNavigationRequest> comparer = RouterNavigationRequest.EquivalenceComparer;
        var parts = new Dictionary<string, Func<int, RouterNavigationRequest>>
        {
            ["route"] = i => Full().WithTarget(new ProductRoute("p" + i)),
            ["uri"] = i => Full().WithTarget(new Uri("/p/" + i, UriKind.Relative)),
            ["metadata"] = i => Full().WithMetadata(RouteMetadata.Empty.With(Campaign, "c" + i)),
            ["source"] = i => Full(source: (NavigationRequestSource)(i % 8)),
            ["disposition"] = i => Full().WithDisposition((RouterNavigationDisposition)(i % 4)),
            ["window"] = i => Full().WithWindowId("w" + i),
            ["provenance"] = i => Full(provenance: new NavigationRequestProvenance(provider: "p" + i)),
        };

        foreach ((string part, Func<int, RouterNavigationRequest> make) in parts)
        {
            var codes = new HashSet<int>();
            var equivalenceCodes = new HashSet<int>();
            for (var i = 0; i < 10; i++)
            {
                codes.Add(make(i).GetHashCode());
                equivalenceCodes.Add(comparer.GetHashCode(make(i)));
            }

            Assert.True(codes.Count > 1, part);
            Assert.True(equivalenceCodes.Count > 1, part);
        }

        var byTime = new HashSet<int>();
        var equivalenceByTime = new HashSet<int>();
        for (var i = 0; i < 10; i++)
        {
            byTime.Add(Full(timestamp: Noon.AddSeconds(i)).GetHashCode());
            equivalenceByTime.Add(comparer.GetHashCode(Full(timestamp: Noon.AddSeconds(i))));
        }

        Assert.True(byTime.Count > 1);
        Assert.Single(equivalenceByTime);
    }

    // The comparer is what a set or a dictionary of requests is made with to keep one of each, whenever it was made.
    [Fact]
    public void ASetMadeWithTheEquivalenceComparerKeepsOneOfEachRequest()
    {
        var set = new HashSet<RouterNavigationRequest>(RouterNavigationRequest.EquivalenceComparer);

        Assert.True(set.Add(Full()));
        Assert.False(set.Add(Full(timestamp: Noon.AddHours(1))));
        Assert.True(set.Add(Full().WithWindowId("third")));
        Assert.Equal(2, set.Count);
        Assert.Same(RouterNavigationRequest.EquivalenceComparer, RouterNavigationRequest.EquivalenceComparer);
    }

    [Fact]
    public void TheEquivalenceComparerHandlesNull()
    {
        IEqualityComparer<RouterNavigationRequest> comparer = RouterNavigationRequest.EquivalenceComparer;

        Assert.True(comparer.Equals(null, null));
        Assert.False(comparer.Equals(Full(), null));
        Assert.False(comparer.Equals(null, Full()));
        Assert.False(Full().IsEquivalentTo(null));
        Assert.Equal("obj", Assert.Throws<ArgumentNullException>(() => comparer.GetHashCode(null!)).ParamName);
    }

    [Fact]
    public void ARequestEqualsItselfAndNotNullOrAnotherType()
    {
        RouterNavigationRequest request = Full();
        RouterNavigationRequest same = request;
        RouterNavigationRequest? none = null;

        Assert.True(request.Equals(same));
        Assert.True(request == same);
        Assert.True(request.IsEquivalentTo(same));
        Assert.False(request.Equals((RouterNavigationRequest?)null));
        Assert.False(request.Equals((object?)null));
        Assert.False(request.Equals(request.Route));
        Assert.True(none == null);
        Assert.False(request == none);
        Assert.False(none == request);
        Assert.True(request != none);
    }

    // A link, a route and metadata can carry values private to the user.
    [Fact]
    public void ToStringShowsNothingOfWhatTheRequestHolds()
    {
        RouterNavigationRequest fromRoute = RouterNavigationRequest.FromRoute(
            new ProductRoute(Secret),
            NavigationRequestSource.Push,
            RouteMetadata.Empty.With(Campaign, Secret),
            windowId: Secret,
            provenance: new NavigationRequestProvenance(correlationId: Secret));
        RouterNavigationRequest fromUri = fromRoute.WithTarget(new Uri("https://example.com/?token=" + Secret));

        Assert.Equal("AdamE.AppNav.Requests.RouterNavigationRequest", fromRoute.ToString());
        Assert.Equal("AdamE.AppNav.Requests.RouterNavigationRequest", fromUri.ToString());
    }

    [Fact]
    public void NoMessageContainsAValue()
    {
        Exception[] thrown =
        [
            Assert.Throws<ArgumentOutOfRangeException>(
                () => RouterNavigationRequest.FromRoute(new ProductRoute(Secret), (NavigationRequestSource)99)),
            Assert.Throws<ArgumentException>(
                () => RouterNavigationRequest.FromRoute(
                    new ProductRoute(Secret), NavigationRequestSource.Test, windowId: " ")),
            Assert.Throws<ArgumentOutOfRangeException>(
                () => Full().WithTarget(new ProductRoute(Secret)).WithDisposition((RouterNavigationDisposition)99)),
        ];

        Assert.All(thrown, exception => Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal));
    }

    // Comparing and hashing a request runs the route's own Equals and GetHashCode, which are the app's code. An
    // exception one of them throws is not the request's: it leaves unchanged, with its own message, so the promise
    // that a message holds no part of a request covers only what the request's own methods raise.
    [Fact]
    public void AnExceptionFromTheRoutesEqualityPropagatesUnchanged()
    {
        RouterNavigationRequest left = RouterNavigationRequest.FromRoute(
            new ThrowingRoute(), NavigationRequestSource.Test, timestamp: Noon);
        RouterNavigationRequest right = RouterNavigationRequest.FromRoute(
            new ThrowingRoute(), NavigationRequestSource.Test, timestamp: Noon);
        var set = new HashSet<RouterNavigationRequest>(RouterNavigationRequest.EquivalenceComparer);

        Assert.Same(ThrowingRoute.Thrown, Assert.Throws<InvalidOperationException>(() => left.Equals(right)));
        Assert.Same(ThrowingRoute.Thrown, Assert.Throws<InvalidOperationException>(() => left.IsEquivalentTo(right)));
        Assert.Same(ThrowingRoute.Thrown, Assert.Throws<InvalidOperationException>(() => left.GetHashCode()));
        Assert.Same(ThrowingRoute.Thrown, Assert.Throws<InvalidOperationException>(() => set.Add(left)));
    }

    // A route whose equality throws, with a message that quotes a value.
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

    private static RouterNavigationRequest Route(
        RouterNavigationDisposition disposition = RouterNavigationDisposition.Auto,
        string? windowId = null,
        DateTimeOffset? timestamp = null)
    {
        return RouterNavigationRequest.FromRoute(
            new ProductRoute("42"),
            NavigationRequestSource.InAppCommand,
            disposition: disposition,
            windowId: windowId,
            timestamp: timestamp);
    }

    // A request with every part given. withProvenance false gives one with no provenance.
    private static RouterNavigationRequest Full(
        NavigationRequestSource source = NavigationRequestSource.AppLink,
        NavigationRequestProvenance? provenance = null,
        DateTimeOffset? timestamp = null,
        bool withProvenance = true)
    {
        return RouterNavigationRequest.FromRoute(
            new ProductRoute("42"),
            source,
            RouteMetadata.Empty.With(Campaign, "spring"),
            RouterNavigationDisposition.Canonical,
            "second",
            withProvenance ? provenance ?? new NavigationRequestProvenance(provider: "branch") : null,
            timestamp ?? Noon);
    }
}
