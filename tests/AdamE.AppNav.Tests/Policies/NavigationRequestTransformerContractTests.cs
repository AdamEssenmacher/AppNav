using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Policies;

// The transformer contract is an interface, with no code of its own to test, and what a caller does with the request
// a transformer returns is the router's to test. These tests check the other side: that transformers can be written,
// as an app writes them, that keep the rules the contract gives a transformer, from nothing but what the contract
// hands them. Each test names one rule and shows a transformer keeping it, so that a change to the context or to
// the request that made a rule impossible to keep would fail here.
public sealed class NavigationRequestTransformerContractTests
{
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    // A transformer keeps a request by returning the one it was given.
    [Theory]
    [InlineData("/products/42")]
    [InlineData("/settings")]
    [InlineData("https://shop.example/p/42")]
    public async Task ATransformerCanKeepTheRequest(string link)
    {
        INavigationRequestTransformer transformer = new OldProductLinks();
        RouterNavigationRequest request = Link(link);

        RouterNavigationRequest result = await transformer.TransformAsync(
            Context(request), TestContext.Current.CancellationToken);

        Assert.Same(request, result);
    }

    // A request made for a route has no URI to rewrite, and a transformer that rewrites links keeps it.
    [Fact]
    public async Task ATransformerCanKeepARequestMadeForARoute()
    {
        INavigationRequestTransformer transformer = new OldProductLinks();
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            new ProductRoute("42"), NavigationRequestSource.InAppCommand, timestamp: Noon);

        RouterNavigationRequest result = await transformer.TransformAsync(
            Context(request), TestContext.Current.CancellationToken);

        Assert.Null(request.Uri);
        Assert.Same(request, result);
    }

    // A transformer changes the target with a copy of the request, which keeps every other part: the metadata, the
    // disposition and the window, and the source, the time and the provenance, which say how the request arrived.
    [Fact]
    public async Task ATransformerCanChangeTheTargetAndKeepEveryOtherPart()
    {
        INavigationRequestTransformer transformer = new OldProductLinks();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        NavigationRequestProvenance provenance = new(provider: "mail", correlationId: "c-1");
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("/p/42", UriKind.Relative),
            NavigationRequestSource.Push,
            metadata,
            RouterNavigationDisposition.Canonical,
            "second",
            provenance,
            Noon);

        RouterNavigationRequest result = await transformer.TransformAsync(
            Context(request), TestContext.Current.CancellationToken);

        Assert.Equal("/products/42", result.Uri!.OriginalString);
        Assert.Null(result.Route);
        Assert.Same(metadata, result.Metadata);
        Assert.Equal(RouterNavigationDisposition.Canonical, result.Disposition);
        Assert.Equal("second", result.WindowId);
        Assert.Equal(NavigationRequestSource.Push, result.Source);
        Assert.Same(provenance, result.Provenance);
        Assert.Equal(Noon, result.Timestamp);
        Assert.Equal(request, result.WithTarget(request.Uri!));

        // The request given is unchanged.
        Assert.Equal("/p/42", request.Uri!.OriginalString);
    }

    // A change of target runs the transformers again on the new request, so a transformer that is given a request it
    // returned keeps it.
    [Fact]
    public async Task ATransformerKeepsARequestItReturned()
    {
        INavigationRequestTransformer transformer = new OldProductLinks();

        RouterNavigationRequest first = await transformer.TransformAsync(
            Context(Link("/p/42")), TestContext.Current.CancellationToken);
        RouterNavigationRequest second = await transformer.TransformAsync(
            Context(first), TestContext.Current.CancellationToken);

        Assert.Equal("/products/42", first.Uri!.OriginalString);
        Assert.Same(first, second);
    }

    // A transformer can put a route in place of a link.
    [Fact]
    public async Task ATransformerCanPutARouteInPlaceOfALink()
    {
        INavigationRequestTransformer transformer = new PreferencesLink();
        RouterNavigationRequest request = Link("/preferences");

        RouterNavigationRequest result = await transformer.TransformAsync(
            Context(request), TestContext.Current.CancellationToken);
        RouterNavigationRequest again = await transformer.TransformAsync(
            Context(result), TestContext.Current.CancellationToken);

        Assert.Null(result.Uri);
        Assert.Equal(new SettingsRoute(), result.Route);
        Assert.Equal(request.Timestamp, result.Timestamp);
        Assert.Same(result, again);
    }

    // A transformer can change a part other than the target, and can read the request's source and the state the app
    // is in to decide. The target stays the same, so this is no redirect.
    [Fact]
    public async Task ATransformerCanChangeAnotherPartFromTheSourceAndTheState()
    {
        INavigationRequestTransformer transformer = new LinksGoToTheActiveWindow();
        RouterNavigationRequest request = Link("/products/42");
        RouterNavigationRequest fromInside = RouterNavigationRequest.FromUri(
            request.Uri!, NavigationRequestSource.InAppCommand, timestamp: Noon);

        RouterNavigationRequest result = await transformer.TransformAsync(
            new NavigationRequestTransformContext(request, Home(), "operation-1"),
            TestContext.Current.CancellationToken);
        RouterNavigationRequest again = await transformer.TransformAsync(
            new NavigationRequestTransformContext(result, Home(), "operation-1"),
            TestContext.Current.CancellationToken);
        RouterNavigationRequest withNoWindow = await transformer.TransformAsync(
            new NavigationRequestTransformContext(request, NavigationState.Empty, "operation-1"),
            TestContext.Current.CancellationToken);
        RouterNavigationRequest keptFromInside = await transformer.TransformAsync(
            new NavigationRequestTransformContext(fromInside, Home(), "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Null(request.WindowId);
        Assert.Equal("main", result.WindowId);
        Assert.Same(request.Uri, result.Uri);
        Assert.Same(result, again);
        Assert.Same(request, withNoWindow);
        Assert.Same(fromInside, keptFromInside);
    }

    // The metadata and the disposition are parts a transformer can change as well, each with its copy method, and
    // the target and how the request arrived stay.
    [Fact]
    public async Task ATransformerCanChangeTheMetadataAndTheDisposition()
    {
        INavigationRequestTransformer transformer = new LinksAreMarkedAndShownInTheDeclaredShape();
        RouterNavigationRequest request = Link("/products/42");

        RouterNavigationRequest result = await transformer.TransformAsync(
            Context(request), TestContext.Current.CancellationToken);
        RouterNavigationRequest again = await transformer.TransformAsync(
            Context(result), TestContext.Current.CancellationToken);

        Assert.True(result.Metadata.TryGet(Campaign, out string? campaign));
        Assert.Equal("link", campaign);
        Assert.Equal(RouterNavigationDisposition.Canonical, result.Disposition);
        Assert.Equal(0, request.Metadata.Count);
        Assert.Equal(RouterNavigationDisposition.Auto, request.Disposition);
        Assert.Same(request.Uri, result.Uri);
        Assert.Equal(request.Source, result.Source);
        Assert.Equal(request.Timestamp, result.Timestamp);
        Assert.Same(result, again);
    }

    // Transformers run one after another, each given the request as the one before it left it. Neither of these two
    // changes the target, so the second is given what the first returned.
    [Fact]
    public async Task ATransformerCanBeGivenWhatAnotherReturned()
    {
        INavigationRequestTransformer first = new LinksGoToTheActiveWindow();
        INavigationRequestTransformer second = new LinksAreMarkedAndShownInTheDeclaredShape();
        RouterNavigationRequest request = Link("/products/42");

        RouterNavigationRequest sent = await first.TransformAsync(
            new NavigationRequestTransformContext(request, Home(), "operation-1"),
            TestContext.Current.CancellationToken);
        RouterNavigationRequest result = await second.TransformAsync(
            new NavigationRequestTransformContext(sent, Home(), "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Same(request.Uri, result.Uri);
        Assert.Equal("main", result.WindowId);
        Assert.Equal(RouterNavigationDisposition.Canonical, result.Disposition);
    }

    // A request made anew keeps how the request arrived only if it is given the source, the time and the provenance
    // of the one it replaces: then it equals the copy that the copy method makes.
    [Fact]
    public void ARequestMadeAnewKeepsHowItArrivedOnlyWhenGivenIt()
    {
        NavigationRequestProvenance provenance = new(provider: "mail");
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("/p/42", UriKind.Relative), NavigationRequestSource.Push, provenance: provenance, timestamp: Noon);
        Uri known = new("/products/42", UriKind.Relative);

        RouterNavigationRequest copy = request.WithTarget(known);
        RouterNavigationRequest anewWithAll = RouterNavigationRequest.FromUri(
            known, request.Source, provenance: request.Provenance, timestamp: request.Timestamp);
        RouterNavigationRequest anewWithout = RouterNavigationRequest.FromUri(known, request.Source, timestamp: Noon);

        Assert.Equal(copy, anewWithAll);
        Assert.NotEqual(copy, anewWithout);
        Assert.Null(anewWithout.Provenance);
    }

    // A transformer that cannot do its work throws. The exception can be thrown by the call itself or carried by the
    // task, and awaiting the call gives it either way.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATransformerCanFailByThrowingFromTheCallOrThroughTheTask(bool throughTheTask)
    {
        INavigationRequestTransformer transformer = new OldProductLinks { FailsThroughTheTask = throughTheTask };

        FormatException exception = await Assert.ThrowsAsync<FormatException>(
            async () => await transformer.TransformAsync(
                Context(Link("/p/")), TestContext.Current.CancellationToken));

        Assert.Equal("An old product link names no product.", exception.Message);
    }

    // A transformer that stops because of the token returns a task that is cancelled, or throws: awaiting the call
    // gives an OperationCanceledException with the token either way.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATransformerCanStopBecauseOfTheTokenByThrowingOrThroughTheTask(bool throughTheTask)
    {
        INavigationRequestTransformer transformer = new OldProductLinks { FailsThroughTheTask = throughTheTask };
        var cancelled = new CancellationToken(canceled: true);

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await transformer.TransformAsync(Context(Link("/p/42")), cancelled));

        Assert.Equal(cancelled, exception.CancellationToken);
    }

    // A transformer need not look at the token: one that returns a request although the token is cancelled has done
    // nothing wrong.
    [Fact]
    public async Task ATransformerNeedNotLookAtTheToken()
    {
        INavigationRequestTransformer transformer = new PreferencesLink();

        RouterNavigationRequest result = await transformer.TransformAsync(
            Context(Link("/preferences")), new CancellationToken(canceled: true));

        Assert.Equal(new SettingsRoute(), result.Route);
    }

    private static RouterNavigationRequest Link(string link)
    {
        return RouterNavigationRequest.FromUri(
            new Uri(link, UriKind.RelativeOrAbsolute), NavigationRequestSource.AppLink, timestamp: Noon);
    }

    private static NavigationRequestTransformContext Context(RouterNavigationRequest request)
    {
        return new NavigationRequestTransformContext(request, NavigationState.Empty, "operation-1");
    }

    // The state of an app that shows its settings screen as the root of its one window.
    private static NavigationState Home()
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry("settings", new SettingsRoute())]))]);
    }

    // Rewrites the links the app once gave out for a product, "/p/42", into the ones its route table knows,
    // "/products/42". It keeps every other request, the ones it has rewritten among them, and absolute links, which
    // this app does not rewrite.
    private sealed class OldProductLinks : INavigationRequestTransformer
    {
        private const string OldPrefix = "/p/";

        // How this transformer fails, for a link it cannot rewrite and for a cancelled token: by throwing from the
        // call, or through the task.
        public bool FailsThroughTheTask { get; init; }

        public ValueTask<RouterNavigationRequest> TransformAsync(
            NavigationRequestTransformContext context,
            CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return FailsThroughTheTask
                    ? ValueTask.FromCanceled<RouterNavigationRequest>(cancellationToken)
                    : throw new OperationCanceledException(cancellationToken);
            }

            RouterNavigationRequest request = context.Request;
            if (request.Uri is not { IsAbsoluteUri: false, OriginalString: var link }
                || !link.StartsWith(OldPrefix, StringComparison.Ordinal))
            {
                return ValueTask.FromResult(request);
            }

            string product = link[OldPrefix.Length..];
            if (product.Length == 0)
            {
                var refused = new FormatException("An old product link names no product.");
                return FailsThroughTheTask
                    ? ValueTask.FromException<RouterNavigationRequest>(refused)
                    : throw refused;
            }

            return ValueTask.FromResult(request.WithTarget(new Uri("/products/" + product, UriKind.Relative)));
        }
    }

    // Puts the settings route in place of the link "/preferences", which the route table has no template for.
    private sealed class PreferencesLink : INavigationRequestTransformer
    {
        public ValueTask<RouterNavigationRequest> TransformAsync(
            NavigationRequestTransformContext context,
            CancellationToken cancellationToken = default)
        {
            RouterNavigationRequest request = context.Request;
            return ValueTask.FromResult(
                request.Uri is { IsAbsoluteUri: false, OriginalString: "/preferences" }
                    ? request.WithTarget(new SettingsRoute())
                    : request);
        }
    }

    // Marks a link that came from outside the app as one, where nothing else marked it, and has it shown in its
    // declared shape where the request left that open.
    private sealed class LinksAreMarkedAndShownInTheDeclaredShape : INavigationRequestTransformer
    {
        public ValueTask<RouterNavigationRequest> TransformAsync(
            NavigationRequestTransformContext context,
            CancellationToken cancellationToken = default)
        {
            RouterNavigationRequest request = context.Request;
            if (request.Source is not NavigationRequestSource.AppLink)
                return ValueTask.FromResult(request);

            if (!request.Metadata.TryGet(Campaign, out _))
                request = request.WithMetadata(request.Metadata.With(Campaign, "link"));
            if (request.Disposition is RouterNavigationDisposition.Auto)
                request = request.WithDisposition(RouterNavigationDisposition.Canonical);
            return ValueTask.FromResult(request);
        }
    }

    // Sends a link that came from outside the app, and names no window, to the window that is active when it
    // arrives, so that it is still for that window if another becomes active before it is shown.
    private sealed class LinksGoToTheActiveWindow : INavigationRequestTransformer
    {
        public ValueTask<RouterNavigationRequest> TransformAsync(
            NavigationRequestTransformContext context,
            CancellationToken cancellationToken = default)
        {
            RouterNavigationRequest request = context.Request;
            bool fromOutside = request.Source is NavigationRequestSource.AppLink or NavigationRequestSource.Push;
            return ValueTask.FromResult(
                fromOutside && request.WindowId is null && context.CurrentState.ActiveWindowId is { } active
                    ? request.WithWindowId(active)
                    : request);
        }
    }
}
