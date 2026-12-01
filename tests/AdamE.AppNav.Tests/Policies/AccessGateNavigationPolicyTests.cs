using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Policies;

public sealed class AccessGateNavigationPolicyTests
{
    private const string Secret = "secret-7f3a";

    private const string NoDecisionMessage =
        "The access evaluator returned no decision. It returns Allow, Redirect or DeferAndRedirect, and refuses a " +
        "request by throwing.";

    private const string SameRouteMessage =
        "The access evaluator redirected a request to the route it already resolved to. An evaluator allows a " +
        "request, sends it to another route than the one it resolved to, or refuses it by throwing.";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteMetadataKey<string> ReturnTo = new("return-to");
    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AGateWithoutAnEvaluatorOrAStoreCannotBeMade()
    {
        ArgumentNullException noEvaluator = Assert.Throws<ArgumentNullException>(
            () => new AccessGateNavigationPolicy(null!, new InMemoryDeferredNavigationRequestStore()));
        ArgumentNullException noStore = Assert.Throws<ArgumentNullException>(
            () => new AccessGateNavigationPolicy(new Evaluator(_ => NavigationAccessDecision.Allow()), null!));
        ArgumentNullException neither = Assert.Throws<ArgumentNullException>(
            () => new AccessGateNavigationPolicy(null!, null!));

        Assert.Equal("evaluator", noEvaluator.ParamName);
        Assert.Equal("deferredRequests", noStore.ParamName);
        Assert.Equal("evaluator", neither.ParamName);
    }

    [Fact]
    public async Task ANullContextThrowsAndTheEvaluatorIsNotAsked()
    {
        var evaluator = new Evaluator(_ => NavigationAccessDecision.Allow());
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(evaluator, store);

        ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(
            async () => await gate.ApplyAsync(null!, TestContext.Current.CancellationToken));

        Assert.Equal("context", exception.ParamName);
        Assert.Empty(evaluator.Calls);
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task TheEvaluatorIsAskedOnceWithTheContextAndTheTokenOfTheGate()
    {
        var evaluator = new Evaluator(_ => NavigationAccessDecision.Allow());
        var gate = new AccessGateNavigationPolicy(evaluator, new RecordingStore());
        NavigationRequestPolicyContext context = Context(RouteRequest(new AccountRoute()), new AccountRoute());
        using var source = new CancellationTokenSource();

        await gate.ApplyAsync(context, source.Token);

        (NavigationRequestPolicyContext asked, CancellationToken token) = Assert.Single(evaluator.Calls);
        Assert.Same(context, asked);
        Assert.Equal(source.Token, token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAllowedRequestGoesOnAsItIsAndTheStoreIsNotTouched(bool madeForAUri)
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(new Evaluator(_ => NavigationAccessDecision.Allow()), store);
        RouterNavigationRequest request = madeForAUri ? Link("/account") : RouteRequest(new AccountRoute());

        RouterNavigationRequest result = await gate.ApplyAsync(
            Context(request, new AccountRoute()), TestContext.Current.CancellationToken);

        Assert.Same(request, result);
        Assert.Equal(0, store.Calls);
    }

    // An allowed request is not compared with anything: the route of the context is not asked.
    [Fact]
    public async Task AnAllowedRequestAsksNothingOfItsRoute()
    {
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.Allow()), new RecordingStore());
        ThrowingRoute route = new();
        RouterNavigationRequest request = Link("/account");

        RouterNavigationRequest result = await gate.ApplyAsync(
            Context(request, route), TestContext.Current.CancellationToken);

        Assert.Same(request, result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARedirectIsACopyThatGoesToTheRouteOfTheDecisionAndKeepsHowTheRequestArrived(bool defers)
    {
        SignInRoute signIn = new();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => Decide(defers, signIn)), new InMemoryDeferredNavigationRequestStore());
        NavigationRequestProvenance provenance = new(provider: "mail", correlationId: "c-1");
        AccountRoute route = new();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route,
            NavigationRequestSource.Push,
            metadata,
            RouterNavigationDisposition.ReplaceCurrent,
            "second",
            provenance,
            Noon);

        RouterNavigationRequest result = await gate.ApplyAsync(
            new NavigationRequestPolicyContext(request, route, metadata, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Same(signIn, result.Route);
        Assert.Null(result.Uri);
        Assert.Same(RouteMetadata.Empty, result.Metadata);
        Assert.Equal(RouterNavigationDisposition.ReplaceCurrent, result.Disposition);
        Assert.Equal("second", result.WindowId);
        Assert.Equal(NavigationRequestSource.Push, result.Source);
        Assert.Equal(Noon, result.Timestamp);
        Assert.Same(provenance, result.Provenance);

        // The request given is unchanged.
        Assert.Same(route, request.Route);
        Assert.Same(metadata, request.Metadata);
        Assert.Equal(RouterNavigationDisposition.ReplaceCurrent, request.Disposition);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARedirectTakesTheMetadataAndTheDispositionOfTheDecision(bool defers)
    {
        RouteMetadata given = RouteMetadata.Empty.With(ReturnTo, "account");
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => Decide(defers, new SignInRoute(), given, RouterNavigationDisposition.Canonical)),
            new InMemoryDeferredNavigationRequestStore());
        AccountRoute route = new();
        RouteMetadata carried = RouteMetadata.Empty.With(Campaign, "spring");
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route, NavigationRequestSource.Push, carried, RouterNavigationDisposition.ReplaceCurrent, timestamp: Noon);

        RouterNavigationRequest result = await gate.ApplyAsync(
            new NavigationRequestPolicyContext(request, route, carried, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Same(given, result.Metadata);
        Assert.Equal(RouterNavigationDisposition.Canonical, result.Disposition);
    }

    // Auto is a disposition a decision can name: it is put in place of the request's, not taken as none.
    [Fact]
    public async Task ARedirectThatNamesAutoGoesOnWithAuto()
    {
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.Redirect(
                new SignInRoute(), null, RouterNavigationDisposition.Auto)),
            new RecordingStore());
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            new AccountRoute(), NavigationRequestSource.Push, null, RouterNavigationDisposition.Contextual);

        RouterNavigationRequest result = await gate.ApplyAsync(
            Context(request, new AccountRoute()), TestContext.Current.CancellationToken);

        Assert.Equal(RouterNavigationDisposition.Auto, result.Disposition);
    }

    // A request made for a URI is sent to the route as well: the copy has the route and no URI, and none of the
    // metadata the request carried or the match read.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARedirectOfARequestMadeForAUriGoesToTheRoute(bool defers)
    {
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => Decide(defers, new SignInRoute())), new InMemoryDeferredNavigationRequestStore());
        RouteMetadata carried = RouteMetadata.Empty.With(Campaign, "spring");
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("/account?return-to=home", UriKind.Relative), NavigationRequestSource.AppLink, carried);

        RouterNavigationRequest result = await gate.ApplyAsync(
            new NavigationRequestPolicyContext(
                request, new AccountRoute(), carried.With(ReturnTo, "home"), NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Equal(new SignInRoute(), result.Route);
        Assert.Null(result.Uri);
        Assert.Equal(0, result.Metadata.Count);
        Assert.Equal(NavigationRequestSource.AppLink, result.Source);
        Assert.Equal(request.Timestamp, result.Timestamp);
    }

    [Fact]
    public async Task ARedirectDoesNotTouchTheStore()
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.Redirect(new SignInRoute())), store);

        await gate.ApplyAsync(
            Context(RouteRequest(new AccountRoute()), new AccountRoute()), TestContext.Current.CancellationToken);

        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task ADeferredRequestIsKeptWholeAndTheNavigationIsSentElsewhere()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(
                new SignInRoute(), null, RouterNavigationDisposition.Canonical)),
            store);
        AccountRoute route = new();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route, NavigationRequestSource.Push, metadata, RouterNavigationDisposition.ReplaceCurrent, "second");

        RouterNavigationRequest result = await gate.ApplyAsync(
            new NavigationRequestPolicyContext(request, route, metadata, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Equal(new SignInRoute(), result.Route);
        Assert.Equal(RouterNavigationDisposition.Canonical, result.Disposition);
        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        RouterNavigationRequest kept = Assert.Single(lease.Requests);
        Assert.Same(request, kept);
        Assert.Same(metadata, kept.Metadata);
        Assert.Equal(RouterNavigationDisposition.ReplaceCurrent, kept.Disposition);
    }

    // A request made for a URI is kept with its URI and with the metadata it carried. What the match read from the
    // link is in the context only, and is read again when the request is replayed.
    [Fact]
    public async Task ADeferredRequestMadeForAUriIsKeptWithItsUriAndWhatItCarried()
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        RouteMetadata carried = RouteMetadata.Empty.With(Campaign, "spring");
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("/account?return-to=home", UriKind.Relative), NavigationRequestSource.AppLink, carried);

        await gate.ApplyAsync(
            new NavigationRequestPolicyContext(
                request, new AccountRoute(), carried.With(ReturnTo, "home"), NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);

        (RouterNavigationRequest kept, _) = Assert.Single(store.Enqueued);
        Assert.Same(request, kept);
        Assert.Equal(1, kept.Metadata.Count);
        Assert.Equal(1, store.Calls);
    }

    [Fact]
    public async Task TheStoreIsGivenTheTokenOfTheGate()
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        using var source = new CancellationTokenSource();

        await gate.ApplyAsync(Context(RouteRequest(new AccountRoute()), new AccountRoute()), source.Token);

        (_, CancellationToken token) = Assert.Single(store.Enqueued);
        Assert.Equal(source.Token, token);
    }

    // The store keeps one of each request, so a request that the gate defers again is not kept twice.
    [Fact]
    public async Task ARequestThatIsDeferredAgainIsKeptOnce()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        RouterNavigationRequest request = RouteRequest(new AccountRoute());

        await gate.ApplyAsync(Context(request, new AccountRoute()), TestContext.Current.CancellationToken);
        await gate.ApplyAsync(Context(request, new AccountRoute()), TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Same(request, Assert.Single(lease.Requests));
    }

    // The gate waits for the store before it returns, so the request is kept by the time the navigation goes on.
    [Fact]
    public async Task TheGateDoesNotReturnBeforeTheRequestIsKept()
    {
        var kept = new TaskCompletionSource();
        var store = new RecordingStore { Enqueue = () => new ValueTask(kept.Task) };
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);

        Task<RouterNavigationRequest> applying = gate.ApplyAsync(
            Context(RouteRequest(new AccountRoute()), new AccountRoute()),
            TestContext.Current.CancellationToken).AsTask();

        Assert.Single(store.Enqueued);
        Assert.False(applying.IsCompleted);

        kept.SetResult();
        RouterNavigationRequest result = await applying;

        Assert.Equal(new SignInRoute(), result.Route);
    }

    [Fact]
    public async Task AnExceptionFromTheStoreComesOutUnchanged()
    {
        var thrown = new InvalidOperationException("The store is full.");
        var store = new RecordingStore { Enqueue = () => throw thrown };
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await gate.ApplyAsync(
                Context(RouteRequest(new AccountRoute()), new AccountRoute()),
                TestContext.Current.CancellationToken));

        Assert.Same(thrown, exception);
    }

    // The gate does not look at the token itself. A store that is given a cancelled token keeps nothing and its call
    // is cancelled, which is what comes out of the gate.
    [Fact]
    public async Task ACancelledTokenAtTheStoreCancelsTheGateAndKeepsNothing()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await gate.ApplyAsync(
                Context(RouteRequest(new AccountRoute()), new AccountRoute()), source.Token));

        Assert.Equal(source.Token, exception.CancellationToken);
        Assert.False(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAllowedOrRedirectedRequestComesBackAlthoughTheTokenIsCancelled(bool redirects)
    {
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => redirects
                ? NavigationAccessDecision.Redirect(new SignInRoute())
                : NavigationAccessDecision.Allow()),
            new RecordingStore());
        RouterNavigationRequest request = RouteRequest(new AccountRoute());
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        RouterNavigationRequest result = await gate.ApplyAsync(Context(request, new AccountRoute()), source.Token);

        Assert.Equal(redirects ? new SignInRoute() : new AccountRoute(), result.Route);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEvaluatorThatReturnsNoDecisionFailsAndNothingIsKept(bool madeForAUri)
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(new Evaluator(_ => null!), store);
        RouterNavigationRequest request = madeForAUri
            ? RouterNavigationRequest.FromUri(
                new Uri("/" + Secret, UriKind.Relative), NavigationRequestSource.AppLink)
            : RouteRequest(new HintedRoute(Secret));

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await gate.ApplyAsync(
                Context(request, new HintedRoute(Secret)), TestContext.Current.CancellationToken));

        Assert.Equal(NoDecisionMessage, exception.Message);
        Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, store.Calls);
    }

    // An evaluator that redirects a request to the route it already resolved to has made a mistake, whichever way
    // the request was made, and nothing is kept.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ARedirectToTheRouteTheRequestResolvedToFailsAndNothingIsKept(bool defers, bool madeForAUri)
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => Decide(
                defers, new HintedRoute(Secret), RouteMetadata.Empty.With(ReturnTo, Secret))),
            store);
        RouterNavigationRequest request = madeForAUri
            ? RouterNavigationRequest.FromUri(
                new Uri("/" + Secret, UriKind.Relative), NavigationRequestSource.AppLink)
            : RouteRequest(new HintedRoute(Secret));

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await gate.ApplyAsync(
                Context(request, new HintedRoute(Secret)), TestContext.Current.CancellationToken));

        Assert.Equal(SameRouteMessage, exception.Message);
        Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, store.Calls);
    }

    // Routes are compared with the app's Equals, not by reference: an equal route of another instance is the same
    // route, and a route of the same type with another value is not.
    [Fact]
    public async Task ARouteOfTheSameTypeWithAnotherValueIsAnotherRoute()
    {
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.Redirect(new HintedRoute("b"))), new RecordingStore());

        RouterNavigationRequest result = await gate.ApplyAsync(
            Context(RouteRequest(new HintedRoute("a")), new HintedRoute("a")),
            TestContext.Current.CancellationToken);

        Assert.Equal(new HintedRoute("b"), result.Route);
    }

    // The route of the context is the one asked whether it equals the route of the decision.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheRouteOfTheContextIsAskedWhetherItEqualsTheRouteOfTheDecision(bool defers)
    {
        AskedRoute ofTheContext = new();
        AskedRoute ofTheDecision = new();
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(new Evaluator(_ => Decide(defers, ofTheDecision)), store);

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await gate.ApplyAsync(
                Context(Link("/account"), ofTheContext), TestContext.Current.CancellationToken));

        Assert.Equal(1, ofTheContext.TimesAsked);
        Assert.Equal(0, ofTheDecision.TimesAsked);
        Assert.Equal(0, store.Calls);
    }

    // A context keeps the route it was given, which can be another instance than the request's. It is the one asked.
    [Fact]
    public async Task ForARequestMadeForARouteTheRouteOfTheContextIsAskedNotTheRequests()
    {
        AskedRoute ofTheRequest = new();
        AskedRoute ofTheContext = new();
        AskedRoute ofTheDecision = new();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.Redirect(ofTheDecision)), new RecordingStore());
        NavigationRequestPolicyContext context = Context(RouteRequest(ofTheRequest), ofTheContext);
        int askedByTheContext = ofTheRequest.TimesAsked;

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await gate.ApplyAsync(context, TestContext.Current.CancellationToken));

        Assert.Equal(askedByTheContext, ofTheRequest.TimesAsked);
        Assert.Equal(1, ofTheContext.TimesAsked);
        Assert.Equal(0, ofTheDecision.TimesAsked);
    }

    // The call that fails keeps nothing, and what an earlier call of the same navigation kept stays: an evaluator
    // that defers a link, and redirects the request for the route it sent to to that same route, fails on the
    // second call, with the link kept.
    [Fact]
    public async Task ARequestKeptByAnEarlierCallStaysWhenALaterCallFails()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        RouterNavigationRequest link = Link("/account");

        RouterNavigationRequest sent = await gate.ApplyAsync(
            Context(link, new AccountRoute()), TestContext.Current.CancellationToken);
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await gate.ApplyAsync(
                Context(sent, new SignInRoute()), TestContext.Current.CancellationToken));

        Assert.Equal(SameRouteMessage, exception.Message);
        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Same(link, Assert.Single(lease.Requests));
    }

    // A replayed request that is deferred again while the lease of the replay holds it is a new deferral to the
    // store: acknowledging the replayed one does not remove it. One that is only redirected is removed for good.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task AReplayedRequestThatIsTurnedAwayAgainStaysOnlyWhenItIsDeferredAgain(bool defersAgain, int left)
    {
        bool defers = true;
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(new Evaluator(_ => Decide(defers, new SignInRoute())), store);
        RouterNavigationRequest link = Link("/account");
        await gate.ApplyAsync(Context(link, new AccountRoute()), TestContext.Current.CancellationToken);

        defers = defersAgain;
        await using (IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken))
        {
            RouterNavigationRequest replayed = await gate.ApplyAsync(
                Context(lease.Requests[0], new AccountRoute()), TestContext.Current.CancellationToken);
            await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);

            Assert.Equal(new SignInRoute(), replayed.Route);
        }

        await using IDeferredNavigationRequestLease next =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Equal(left, next.Requests.Count);
    }

    // The same for an evaluator that refuses by throwing: the link the first call kept stays.
    [Fact]
    public async Task ARequestKeptByAnEarlierCallStaysWhenTheEvaluatorThenThrows()
    {
        var thrown = new UnauthorizedAccessException("Not for this user.");
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(context => context.Route is SignInRoute
                ? throw thrown
                : NavigationAccessDecision.DeferAndRedirect(new SignInRoute())),
            store);
        RouterNavigationRequest link = Link("/account");

        RouterNavigationRequest sent = await gate.ApplyAsync(
            Context(link, new AccountRoute()), TestContext.Current.CancellationToken);
        UnauthorizedAccessException exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            async () => await gate.ApplyAsync(
                Context(sent, new SignInRoute()), TestContext.Current.CancellationToken));

        Assert.Same(thrown, exception);
        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Same(link, Assert.Single(lease.Requests));
    }

    // The store says whether two requests are the same, on the request as the gate was given it. A request that
    // something before the gate changed in another way each time is another request, and is kept beside the first.
    [Fact]
    public async Task ARequestThatReachesTheGateChangedIsKeptBesideTheFirst()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        RouterNavigationRequest first = Link("/account").WithMetadata(RouteMetadata.Empty.With(Campaign, "one"));
        RouterNavigationRequest second = Link("/account").WithMetadata(RouteMetadata.Empty.With(Campaign, "two"));

        await gate.ApplyAsync(
            new NavigationRequestPolicyContext(
                first, new AccountRoute(), first.Metadata, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);
        await gate.ApplyAsync(
            new NavigationRequestPolicyContext(
                second, new AccountRoute(), second.Metadata, NavigationState.Empty, "operation-2"),
            TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Equal([first, second], lease.Requests);
    }

    // A replayed request that reaches the gate changed, and is deferred again, is not the leased one to the store:
    // it is added after the others, and the replayed one stays as well unless it is acknowledged.
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task AReplayedRequestThatReachesTheGateChangedIsAddedAfterTheOthers(bool acknowledged, int left)
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        RouterNavigationRequest link = Link("/account");
        RouterNavigationRequest other = Link("/settings");
        await gate.ApplyAsync(Context(link, new AccountRoute()), TestContext.Current.CancellationToken);
        await gate.ApplyAsync(Context(other, new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest changed = link.WithMetadata(RouteMetadata.Empty.With(Campaign, "replay"));

        await using (IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken))
        {
            await gate.ApplyAsync(
                new NavigationRequestPolicyContext(
                    changed, new AccountRoute(), changed.Metadata, NavigationState.Empty, "operation-2"),
                TestContext.Current.CancellationToken);
            if (acknowledged)
                await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        }

        await using IDeferredNavigationRequestLease next =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Equal(left + 1, next.Requests.Count);
        Assert.Same(changed, next.Requests[^1]);
        Assert.Equal(acknowledged, !next.Requests.Contains(link, ReferenceEqualityComparer.Instance));
    }

    // A replay that changes the request in the same way as an earlier replay did meets the changed request in the
    // store: it is not added again. The lease holds it, so it is a new deferral in its place.
    [Fact]
    public async Task AReplayedRequestThatReachesTheGateChangedAsBeforeIsNotAddedAgain()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute())), store);
        RouterNavigationRequest link = Link("/account");
        await gate.ApplyAsync(Context(link, new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest changed = link.WithMetadata(RouteMetadata.Empty.With(Campaign, "replay"));
        RouterNavigationRequest changedAgain = link.WithMetadata(RouteMetadata.Empty.With(Campaign, "replay"));

        await using (await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken))
        {
            await gate.ApplyAsync(Replayed(changed), TestContext.Current.CancellationToken);
        }

        await using (IDeferredNavigationRequestLease second =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken))
        {
            Assert.Equal([link, changed], second.Requests);
            await gate.ApplyAsync(Replayed(changedAgain), TestContext.Current.CancellationToken);
            await second.AcknowledgeAsync(1, TestContext.Current.CancellationToken);
        }

        await using IDeferredNavigationRequestLease next =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, next.Requests.Count);
        Assert.Same(link, next.Requests[0]);
        Assert.Same(changedAgain, next.Requests[1]);

        static NavigationRequestPolicyContext Replayed(RouterNavigationRequest request)
        {
            return new NavigationRequestPolicyContext(
                request, new AccountRoute(), request.Metadata, NavigationState.Empty, "operation-2");
        }
    }

    // An evaluator that sends one route to a second and the second back to the first. For a request made for the
    // first route, the second redirect goes to a target the navigation has had, which a router fails as a loop: the
    // gate has by then kept two requests.
    [Fact]
    public async Task ARouteRequestSentBetweenTwoRoutesLeavesTwoRequestsKept()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(new Evaluator(BetweenTwoRoutes), store);
        RouterNavigationRequest asked = RouteRequest(new AccountRoute());

        RouterNavigationRequest sent = await gate.ApplyAsync(
            Context(asked, new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest back = await gate.ApplyAsync(
            Context(sent, new SignInRoute()), TestContext.Current.CancellationToken);

        Assert.Equal(asked.Route, back.Route);
        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, lease.Requests.Count);
        Assert.Same(asked, lease.Requests[0]);
        Assert.Same(sent, lease.Requests[1]);
    }

    // For a request made for a URI, the redirect back to the first route is to a target the navigation has not had,
    // since a URI and a route are never the same target. The gate is given that copy too, and the third redirect is
    // the one that repeats a target: the gate has by then kept three requests.
    [Fact]
    public async Task ALinkSentBetweenTwoRoutesLeavesThreeRequestsKept()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(new Evaluator(BetweenTwoRoutes), store);
        RouterNavigationRequest link = Link("/account");

        RouterNavigationRequest sent = await gate.ApplyAsync(
            Context(link, new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest back = await gate.ApplyAsync(
            Context(sent, new SignInRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest again = await gate.ApplyAsync(
            Context(back, new AccountRoute()), TestContext.Current.CancellationToken);

        Assert.Null(link.Route);
        Assert.Equal(new AccountRoute(), back.Route);
        Assert.Equal(sent.Route, again.Route);
        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3, lease.Requests.Count);
        Assert.Same(link, lease.Requests[0]);
        Assert.Same(sent, lease.Requests[1]);
        Assert.Same(back, lease.Requests[2]);
    }

    // An evaluator need not allow the route it sends to: it can send that request on to a third route and allow
    // that one. Each target is another, so the gate takes every decision.
    [Fact]
    public async Task AnEvaluatorCanSendTheRouteItSentToOnToAThird()
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(context => context.Route switch
            {
                AccountRoute => NavigationAccessDecision.Redirect(new SignInRoute()),
                SignInRoute => NavigationAccessDecision.Redirect(new HintedRoute("choose")),
                _ => NavigationAccessDecision.Allow(),
            }),
            store);
        RouterNavigationRequest link = Link("/account");

        RouterNavigationRequest first = await gate.ApplyAsync(
            Context(link, new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest second = await gate.ApplyAsync(
            Context(first, new SignInRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest third = await gate.ApplyAsync(
            Context(second, new HintedRoute("choose")), TestContext.Current.CancellationToken);

        Assert.Equal(new SignInRoute(), first.Route);
        Assert.Equal(new HintedRoute("choose"), second.Route);
        Assert.Same(second, third);
        Assert.Equal(0, store.Calls);
    }

    // A null context fails through the task, like every failure of the gate: the call itself does not throw.
    [Fact]
    public void ANullContextFailsThroughTheTask()
    {
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.Allow()), new RecordingStore());

        ValueTask<RouterNavigationRequest> applying = gate.ApplyAsync(null!, TestContext.Current.CancellationToken);

        Assert.True(applying.IsFaulted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExceptionFromTheEqualsOfTheRouteComesOutUnchangedAndNothingIsKept(bool defers)
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(new Evaluator(_ => Decide(defers, new SignInRoute())), store);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await gate.ApplyAsync(
                Context(Link("/account"), new ThrowingRoute()), TestContext.Current.CancellationToken));

        Assert.Same(ThrowingRoute.Thrown, exception);
        Assert.Equal(0, store.Calls);
    }

    // An evaluator refuses a request by throwing. The gate catches nothing, whether the exception is thrown by the
    // call or carried by the task.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExceptionFromTheEvaluatorComesOutUnchangedAndNothingIsKept(bool throughTheTask)
    {
        var thrown = new UnauthorizedAccessException("Not for this user.");
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => throw thrown) { FailsThroughTheTask = throughTheTask }, store);

        UnauthorizedAccessException exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            async () => await gate.ApplyAsync(
                Context(RouteRequest(new AccountRoute()), new AccountRoute()),
                TestContext.Current.CancellationToken));

        Assert.Same(thrown, exception);
        Assert.Equal(0, store.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEvaluatorThatStopsBecauseOfTheTokenCancelsTheGate(bool throughTheTask)
    {
        var store = new RecordingStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(_ => NavigationAccessDecision.DeferAndRedirect(new SignInRoute()))
            {
                LooksAtTheToken = true,
                FailsThroughTheTask = throughTheTask,
            },
            store);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await gate.ApplyAsync(
                Context(RouteRequest(new AccountRoute()), new AccountRoute()), source.Token));

        Assert.Equal(source.Token, exception.CancellationToken);
        Assert.Equal(0, store.Calls);
    }

    // The whole of a sign-in, as a router would run it: a link is turned away and kept, the gate is given the request
    // for the sign-in screen and lets it go on, and once the user has signed in, the request that was kept is allowed.
    [Fact]
    public async Task ALinkIsKeptThroughSignInAndAllowedAfterwards()
    {
        bool signedIn = false;
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(
            new Evaluator(context => signedIn || context.Route is SignInRoute
                ? NavigationAccessDecision.Allow()
                : context.Request.Source is NavigationRequestSource.AppLink
                    ? NavigationAccessDecision.DeferAndRedirect(new SignInRoute())
                    : NavigationAccessDecision.Redirect(new SignInRoute())),
            store);
        RouterNavigationRequest link = Link("/account");
        RouterNavigationRequest command = RouteRequest(new AccountRoute());

        RouterNavigationRequest sent = await gate.ApplyAsync(
            Context(link, new AccountRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest atSignIn = await gate.ApplyAsync(
            Context(sent, new SignInRoute()), TestContext.Current.CancellationToken);
        RouterNavigationRequest commandSent = await gate.ApplyAsync(
            Context(command, new AccountRoute()), TestContext.Current.CancellationToken);

        Assert.Equal(new SignInRoute(), sent.Route);
        Assert.Same(sent, atSignIn);
        Assert.Equal(new SignInRoute(), commandSent.Route);

        signedIn = true;
        await using IDeferredNavigationRequestLease lease =
            await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
        RouterNavigationRequest kept = Assert.Single(lease.Requests);
        RouterNavigationRequest replayed = await gate.ApplyAsync(
            Context(kept, new AccountRoute()), TestContext.Current.CancellationToken);

        Assert.Same(link, kept);
        Assert.Same(link, replayed);
    }

    private static NavigationAccessDecision Decide(
        bool defers,
        AppRoute route,
        RouteMetadata? metadata = null,
        RouterNavigationDisposition? disposition = null)
    {
        return defers
            ? NavigationAccessDecision.DeferAndRedirect(route, metadata, disposition)
            : NavigationAccessDecision.Redirect(route, metadata, disposition);
    }

    private static NavigationAccessDecision BetweenTwoRoutes(NavigationRequestPolicyContext context)
    {
        return NavigationAccessDecision.DeferAndRedirect(
            context.Route is AccountRoute ? new SignInRoute() : new AccountRoute());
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

    private sealed record SignInRoute : AppRoute;

    private sealed record AccountRoute : AppRoute;

    private sealed record HintedRoute(string Hint) : AppRoute;

    // A route that is equal to every other of its type, and counts how often it is asked.
    private sealed record AskedRoute : AppRoute
    {
        public int TimesAsked { get; private set; }

        public bool Equals(AskedRoute? other)
        {
            TimesAsked++;
            return other is not null;
        }

        public override int GetHashCode()
        {
            return 0;
        }
    }

    private sealed record ThrowingRoute : AppRoute
    {
        public static readonly InvalidOperationException Thrown = new("Equals was called.");

        public bool Equals(ThrowingRoute? other)
        {
            throw Thrown;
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

    private sealed class Evaluator(Func<NavigationRequestPolicyContext, NavigationAccessDecision> decide)
        : INavigationAccessEvaluator
    {
        public List<(NavigationRequestPolicyContext Context, CancellationToken Token)> Calls { get; } = [];

        public bool LooksAtTheToken { get; init; }

        public bool FailsThroughTheTask { get; init; }

        public ValueTask<NavigationAccessDecision> EvaluateAsync(
            NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((context, cancellationToken));
            try
            {
                if (LooksAtTheToken)
                    cancellationToken.ThrowIfCancellationRequested();

                return ValueTask.FromResult(decide(context));
            }
            catch (OperationCanceledException) when (FailsThroughTheTask)
            {
                return ValueTask.FromCanceled<NavigationAccessDecision>(cancellationToken);
            }
            catch (Exception exception) when (FailsThroughTheTask)
            {
                return ValueTask.FromException<NavigationAccessDecision>(exception);
            }
        }
    }

    // A store that records what it is asked, and keeps nothing.
    private sealed class RecordingStore : IDeferredNavigationRequestStore
    {
        public int Calls { get; private set; }

        public List<(RouterNavigationRequest Request, CancellationToken Token)> Enqueued { get; } = [];

        public Func<ValueTask> Enqueue { get; init; } = () => ValueTask.CompletedTask;

        public ValueTask<bool> HasDeferredRequestsAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return ValueTask.FromResult(false);
        }

        public ValueTask EnqueueAsync(RouterNavigationRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            Enqueued.Add((request, cancellationToken));
            return Enqueue();
        }

        public ValueTask<IDeferredNavigationRequestLease> AcquireReplayLeaseAsync(
            CancellationToken cancellationToken = default)
        {
            Calls++;
            throw new NotSupportedException();
        }

        public ValueTask ClearAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return ValueTask.CompletedTask;
        }
    }
}
