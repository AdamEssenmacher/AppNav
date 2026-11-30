using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Policies;

// The policy contract is an interface, with no code of its own to test, and what a caller does with the request a
// policy returns is the router's to test. These tests check the other side: that policies can be written, as an app
// writes them, that keep the rules the contract gives a policy, from nothing but what the contract hands them. Each
// test names one rule and shows a policy keeping it, or shows what the request and the context offer for keeping it,
// so that a change to the context or to the request that made a rule impossible to keep would fail here.
public sealed class NavigationRequestPolicyContractTests
{
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteMetadataKey<bool> Marked = new("marked");
    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    // A policy lets a request go on by returning the one it was given.
    [Fact]
    public async Task APolicyCanLetARequestGoOn()
    {
        INavigationRequestPolicy policy = new SignInFirst { SignedIn = true };
        RouterNavigationRequest request = RouteRequest(new AccountRoute());

        RouterNavigationRequest result = await policy.ApplyAsync(
            Context(request, new AccountRoute()), TestContext.Current.CancellationToken);

        Assert.Same(request, result);
    }

    // A policy sends a request somewhere else with a copy that has another target. The copy keeps how the request
    // arrived: its source, its time and its provenance. It keeps the disposition and the window as well, and this
    // policy leaves the metadata of the request behind, which was meant for the screen that was asked for.
    [Fact]
    public async Task APolicyCanSendARequestSomewhereElseAndKeepHowItArrived()
    {
        INavigationRequestPolicy policy = new SignInFirst { SignedIn = false };
        NavigationRequestProvenance provenance = new(provider: "mail", correlationId: "c-1");
        AccountRoute route = new();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route,
            NavigationRequestSource.Push,
            metadata,
            RouterNavigationDisposition.Contextual,
            "second",
            provenance,
            Noon);

        RouterNavigationRequest result = await policy.ApplyAsync(
            new NavigationRequestPolicyContext(request, route, metadata, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Equal(new SignInRoute(), result.Route);
        Assert.Equal(0, result.Metadata.Count);
        Assert.Equal(NavigationRequestSource.Push, result.Source);
        Assert.Equal(Noon, result.Timestamp);
        Assert.Same(provenance, result.Provenance);
        Assert.Equal(RouterNavigationDisposition.Contextual, result.Disposition);
        Assert.Equal("second", result.WindowId);

        // The request given is unchanged.
        Assert.Same(route, request.Route);
        Assert.Same(metadata, request.Metadata);
    }

    // A redirect runs the policies again on the new request, so a policy lets the request it sent elsewhere go on.
    [Fact]
    public async Task APolicyLetsTheRequestItSentElsewhereGoOn()
    {
        INavigationRequestPolicy policy = new SignInFirst { SignedIn = false };

        RouterNavigationRequest sent = await policy.ApplyAsync(
            Context(RouteRequest(new AccountRoute()), new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest again = await policy.ApplyAsync(
            Context(sent, new SignInRoute()), TestContext.Current.CancellationToken);

        Assert.Equal(new SignInRoute(), sent.Route);
        Assert.Same(sent, again);
    }

    // For a request made for a URI the request has no route, so a policy that read the destination from the request
    // would have nothing: it reads the route of the context.
    [Fact]
    public async Task APolicyCanDecideARequestMadeForAUriFromTheRouteOfTheContext()
    {
        INavigationRequestPolicy policy = new SignInFirst { SignedIn = false };
        RouterNavigationRequest account = Link("/account");
        RouterNavigationRequest signIn = Link("/sign-in");

        RouterNavigationRequest sent = await policy.ApplyAsync(
            Context(account, new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest kept = await policy.ApplyAsync(
            Context(signIn, new SignInRoute()), TestContext.Current.CancellationToken);

        Assert.Null(account.Route);
        Assert.Null(sent.Uri);
        Assert.Equal(new SignInRoute(), sent.Route);
        Assert.Same(signIn, kept);
    }

    // A policy can read the metadata of the context, which for a request made for a URI has what the match read
    // from the link, as the request's own metadata has not.
    [Fact]
    public async Task APolicyCanReadTheMetadataTheMatchRead()
    {
        INavigationRequestPolicy policy = new NoCampaignLinksToSettings();
        RouterNavigationRequest request = Link("/settings?campaign=spring");
        RouteMetadata read = RouteMetadata.Empty.With(Campaign, "spring");

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await policy.ApplyAsync(
                new NavigationRequestPolicyContext(
                    request, new SettingsRoute(), read, NavigationState.Empty, "operation-1"),
                TestContext.Current.CancellationToken));
        RouterNavigationRequest kept = await policy.ApplyAsync(
            Context(request, new SettingsRoute()), TestContext.Current.CancellationToken);

        Assert.Equal(0, request.Metadata.Count);
        Assert.Equal("A campaign link cannot open the settings.", exception.Message);
        Assert.Same(request, kept);
    }

    // A policy can change a part other than the target, and can read the request's source and the state the app is
    // in to decide. The target stays the same, so this is no redirect.
    [Fact]
    public async Task APolicyCanChangeAnotherPartFromTheSourceAndTheState()
    {
        INavigationRequestPolicy policy = new OutsideProductsReplaceTheProductOnTop();
        ProductRoute route = new("2");
        RouterNavigationRequest fromOutside = RouterNavigationRequest.FromRoute(
            route, NavigationRequestSource.AppLink, timestamp: Noon);
        RouterNavigationRequest fromInside = RouterNavigationRequest.FromRoute(
            route, NavigationRequestSource.InAppCommand, timestamp: Noon);

        RouterNavigationRequest result = await policy.ApplyAsync(
            new NavigationRequestPolicyContext(fromOutside, route, RouteMetadata.Empty, OnAProduct(), "operation-1"),
            TestContext.Current.CancellationToken);
        RouterNavigationRequest again = await policy.ApplyAsync(
            new NavigationRequestPolicyContext(result, route, RouteMetadata.Empty, OnAProduct(), "operation-1"),
            TestContext.Current.CancellationToken);
        RouterNavigationRequest keptOnAnEmptyState = await policy.ApplyAsync(
            Context(fromOutside, route), TestContext.Current.CancellationToken);
        RouterNavigationRequest keptFromInside = await policy.ApplyAsync(
            new NavigationRequestPolicyContext(fromInside, route, RouteMetadata.Empty, OnAProduct(), "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Equal(RouterNavigationDisposition.ReplaceCurrent, result.Disposition);
        Assert.Same(route, result.Route);
        Assert.Equal(fromOutside.Source, result.Source);
        Assert.Same(result, again);
        Assert.Same(fromOutside, keptOnAnEmptyState);
        Assert.Same(fromInside, keptFromInside);
    }

    // The metadata of a copy with another target is the metadata the request carried. For a request made for a URI
    // that is without what the match read from the link, which only the context has: a policy that wants it at
    // the place it sends the request to puts it there.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APolicyThatSendsARequestSomewhereElseSaysWhatMetadataGoesThere(bool takesTheMetadataAlong)
    {
        INavigationRequestPolicy policy = new SignInFirst { TakesTheMetadataAlong = takesTheMetadataAlong };
        RouterNavigationRequest request = Link("/account?campaign=spring");
        RouteMetadata read = RouteMetadata.Empty.With(Campaign, "spring");

        RouterNavigationRequest sent = await policy.ApplyAsync(
            new NavigationRequestPolicyContext(request, new AccountRoute(), read, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Equal(0, request.Metadata.Count);
        Assert.Equal(0, request.WithTarget(new SignInRoute()).Metadata.Count);
        Assert.Equal(new SignInRoute(), sent.Route);
        Assert.Equal(takesTheMetadataAlong, sent.Metadata.TryGet(Campaign, out string? campaign));
        Assert.Equal(takesTheMetadataAlong ? "spring" : null, campaign);
    }

    // A policy changes the metadata of a request made for a URI in what the request carries. The next context is made
    // here by hand, as a router is to make it: with that together with what the match read from the link, a value of
    // the request kept over the link's. Such a context can be made, so a policy can put another value in place of one
    // the link gave and can add an entry, and a context that kept the link's value over the request's cannot be made.
    [Fact]
    public async Task APolicyCanReplaceAndAddToTheMetadataOfARequestMadeForAUri()
    {
        INavigationRequestPolicy policy = new CampaignsAreMarkedAsFromALink();
        RouterNavigationRequest request = Link("/settings?campaign=spring");
        SettingsRoute route = new();
        RouteMetadata read = RouteMetadata.Empty.With(Campaign, "spring");

        RouterNavigationRequest changed = await policy.ApplyAsync(
            new NavigationRequestPolicyContext(request, route, read, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);
        RouteMetadata combined = read.With(Campaign, "link:spring").With(Marked, true);
        NavigationRequestPolicyContext next = new(changed, route, combined, NavigationState.Empty, "operation-1");
        RouterNavigationRequest again = await policy.ApplyAsync(next, TestContext.Current.CancellationToken);

        Assert.Same(request.Uri, changed.Uri);
        Assert.Equal(RouteMetadata.Empty.With(Campaign, "link:spring").With(Marked, true), changed.Metadata);
        Assert.Same(changed, again);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentException>(() => new NavigationRequestPolicyContext(
                changed, route, read.With(Marked, true), NavigationState.Empty, "operation-1")).ParamName);
    }

    // Emptying what a request carries takes nothing from what the match read from the link: a context for the emptied
    // request can still hold it, since the metadata of a context can have more than the request's. That a router
    // gives the next policy this metadata is the router's to test.
    [Fact]
    public void AContextForAnEmptiedRequestCanStillHoldWhatTheMatchRead()
    {
        RouterNavigationRequest request = Link("/settings?campaign=spring");
        RouteMetadata read = RouteMetadata.Empty.With(Campaign, "spring");

        RouterNavigationRequest emptied = request.WithMetadata(RouteMetadata.Empty);
        NavigationRequestPolicyContext next = new(
            emptied, new SettingsRoute(), read, NavigationState.Empty, "operation-1");

        Assert.Equal(0, emptied.Metadata.Count);
        Assert.True(next.Metadata.TryGet(Campaign, out string? campaign));
        Assert.Equal("spring", campaign);
    }

    // Policies run one after another, each given the request as the one before it left it. The first of these two
    // does not change the target, so the second is given what the first returned, with the same route.
    [Fact]
    public async Task APolicyCanBeGivenWhatAnotherReturned()
    {
        INavigationRequestPolicy first = new OutsideProductsReplaceTheProductOnTop();
        INavigationRequestPolicy second = new SignInFirst { SignedIn = true };
        ProductRoute route = new("2");
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route, NavigationRequestSource.AppLink, timestamp: Noon);

        RouterNavigationRequest replaced = await first.ApplyAsync(
            new NavigationRequestPolicyContext(request, route, RouteMetadata.Empty, OnAProduct(), "operation-1"),
            TestContext.Current.CancellationToken);
        RouterNavigationRequest result = await second.ApplyAsync(
            new NavigationRequestPolicyContext(replaced, route, RouteMetadata.Empty, OnAProduct(), "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Equal(RouterNavigationDisposition.ReplaceCurrent, replaced.Disposition);
        Assert.Same(replaced, result);
    }

    // A request made anew keeps how the request arrived only if it is made with the source, the time and the
    // provenance of the one it replaces: then it equals the copy that the copy methods make.
    [Fact]
    public void ARequestMadeAnewKeepsHowItArrivedOnlyWhenMadeWithIt()
    {
        NavigationRequestProvenance provenance = new(provider: "mail");
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            new AccountRoute(), NavigationRequestSource.Push, provenance: provenance, timestamp: Noon);

        RouterNavigationRequest copy = request.WithTarget(new SignInRoute());
        RouterNavigationRequest anewWithAll = RouterNavigationRequest.FromRoute(
            new SignInRoute(), request.Source, provenance: request.Provenance, timestamp: request.Timestamp);
        RouterNavigationRequest anewWithout = RouterNavigationRequest.FromRoute(
            new SignInRoute(), NavigationRequestSource.InAppCommand, timestamp: Noon);

        Assert.Equal(copy, anewWithAll);
        Assert.NotEqual(copy, anewWithout);
        Assert.Null(anewWithout.Provenance);
    }

    // A policy refuses a request outright by throwing. The exception can be thrown by the call itself or carried by
    // the task, and awaiting the call gives it either way.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APolicyCanRefuseARequestByThrowingFromTheCallOrThroughTheTask(bool throughTheTask)
    {
        INavigationRequestPolicy policy = new NoFilesFromOutside { FailsThroughTheTask = throughTheTask };
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            new FileRoute("notes.txt"), NavigationRequestSource.QrCode, timestamp: Noon);

        UnauthorizedAccessException exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            async () => await policy.ApplyAsync(
                Context(request, request.Route!), TestContext.Current.CancellationToken));
        RouterNavigationRequest fromInside = RouteRequest(new FileRoute("notes.txt"));

        Assert.Equal("A file cannot be opened from outside the app.", exception.Message);
        Assert.Same(
            fromInside,
            await policy.ApplyAsync(Context(fromInside, fromInside.Route!), TestContext.Current.CancellationToken));
    }

    // A policy that stops because of the token returns a task that is cancelled, or throws: awaiting the call gives
    // an OperationCanceledException with the token either way.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APolicyCanStopBecauseOfTheTokenByThrowingOrThroughTheTask(bool throughTheTask)
    {
        INavigationRequestPolicy policy = new NoFilesFromOutside { FailsThroughTheTask = throughTheTask };
        var cancelled = new CancellationToken(canceled: true);
        RouterNavigationRequest request = RouteRequest(new SettingsRoute());

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await policy.ApplyAsync(Context(request, request.Route!), cancelled));

        Assert.Equal(cancelled, exception.CancellationToken);
    }

    // A policy need not look at the token: one that returns a request although the token is cancelled has done
    // nothing wrong.
    [Fact]
    public async Task APolicyNeedNotLookAtTheToken()
    {
        INavigationRequestPolicy policy = new SignInFirst { SignedIn = false };
        RouterNavigationRequest request = RouteRequest(new AccountRoute());

        RouterNavigationRequest result = await policy.ApplyAsync(
            Context(request, request.Route!), new CancellationToken(canceled: true));

        Assert.Equal(new SignInRoute(), result.Route);
    }

    private static RouterNavigationRequest RouteRequest(AppRoute route)
    {
        return RouterNavigationRequest.FromRoute(route, NavigationRequestSource.InAppCommand, timestamp: Noon);
    }

    private static RouterNavigationRequest Link(string link)
    {
        return RouterNavigationRequest.FromUri(
            new Uri(link, UriKind.Relative), NavigationRequestSource.AppLink, timestamp: Noon);
    }

    // A context for a request that carries no metadata, whose match read none, on an empty state.
    private static NavigationRequestPolicyContext Context(RouterNavigationRequest request, AppRoute route)
    {
        return new NavigationRequestPolicyContext(
            request, route, RouteMetadata.Empty, NavigationState.Empty, "operation-1");
    }

    // Whether a source is outside the app, as the requests guide groups them. The requests the router makes itself are
    // neither inside nor outside.
    private static bool IsFromOutside(NavigationRequestSource source)
    {
        return source is NavigationRequestSource.Unknown
            or NavigationRequestSource.AppLink
            or NavigationRequestSource.Push
            or NavigationRequestSource.QrCode;
    }

    // The state of an app that shows a product over its settings screen, in its one window.
    private static NavigationState OnAProduct()
    {
        return new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "root",
                    [new RouteEntry("settings", new SettingsRoute()), new RouteEntry("p1", new ProductRoute("1"))])),
        ]);
    }

    private sealed record SignInRoute : AppRoute;

    private sealed record AccountRoute : AppRoute;

    // Sends every request to the sign-in screen while no user is signed in, the sign-in screen itself excepted. It
    // leaves the metadata of the request behind, or takes along the metadata the request resolved to.
    private sealed class SignInFirst : INavigationRequestPolicy
    {
        public bool SignedIn { get; init; }

        public bool TakesTheMetadataAlong { get; init; }

        public ValueTask<RouterNavigationRequest> ApplyAsync(
            NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default)
        {
            if (SignedIn || context.Route is SignInRoute)
                return ValueTask.FromResult(context.Request);

            RouteMetadata metadata = TakesTheMetadataAlong ? context.Metadata : RouteMetadata.Empty;
            return ValueTask.FromResult(context.Request.WithTarget(new SignInRoute()).WithMetadata(metadata));
        }
    }

    // Marks the campaign of a request as one that a link gave, once.
    private sealed class CampaignsAreMarkedAsFromALink : INavigationRequestPolicy
    {
        public ValueTask<RouterNavigationRequest> ApplyAsync(
            NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default)
        {
            RouterNavigationRequest request = context.Request;
            if (context.Metadata.TryGet(Marked, out _) || !context.Metadata.TryGet(Campaign, out string? campaign))
                return ValueTask.FromResult(request);

            return ValueTask.FromResult(request.WithMetadata(
                request.Metadata.With(Campaign, "link:" + campaign).With(Marked, true)));
        }
    }

    // Refuses a link that carries a campaign and leads to the settings screen.
    private sealed class NoCampaignLinksToSettings : INavigationRequestPolicy
    {
        public ValueTask<RouterNavigationRequest> ApplyAsync(
            NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default)
        {
            return context.Route is SettingsRoute && context.Metadata.TryGet(Campaign, out _)
                ? throw new InvalidOperationException("A campaign link cannot open the settings.")
                : ValueTask.FromResult(context.Request);
        }
    }

    // Has a product that is asked for from outside the app take the place of the product the app shows on top, where
    // the request left open how it is to be shown.
    private sealed class OutsideProductsReplaceTheProductOnTop : INavigationRequestPolicy
    {
        public ValueTask<RouterNavigationRequest> ApplyAsync(
            NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default)
        {
            RouterNavigationRequest request = context.Request;
            bool fromOutside = IsFromOutside(request.Source);
            bool onAProduct = context.CurrentState.ActiveWindow is { Root: StackNode { Top.Route: ProductRoute } };
            return ValueTask.FromResult(
                context.Route is ProductRoute
                && fromOutside
                && onAProduct
                && request.Disposition is RouterNavigationDisposition.Auto
                    ? request.WithDisposition(RouterNavigationDisposition.ReplaceCurrent)
                    : request);
        }
    }

    // Refuses a file that is asked for from outside the app.
    private sealed class NoFilesFromOutside : INavigationRequestPolicy
    {
        // How this policy fails, for a request it refuses and for a cancelled token: by throwing from the call, or
        // through the task.
        public bool FailsThroughTheTask { get; init; }

        public ValueTask<RouterNavigationRequest> ApplyAsync(
            NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return FailsThroughTheTask
                    ? ValueTask.FromCanceled<RouterNavigationRequest>(cancellationToken)
                    : throw new OperationCanceledException(cancellationToken);
            }

            if (context.Route is not FileRoute || !IsFromOutside(context.Request.Source))
                return ValueTask.FromResult(context.Request);

            var refused = new UnauthorizedAccessException("A file cannot be opened from outside the app.");
            return FailsThroughTheTask
                ? ValueTask.FromException<RouterNavigationRequest>(refused)
                : throw refused;
        }
    }
}
