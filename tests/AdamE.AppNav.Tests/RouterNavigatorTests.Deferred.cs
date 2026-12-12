using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;

namespace AdamE.AppNav.Tests;

public sealed partial class RouterNavigatorTests
{
    [Fact]
    public async Task RestoredLinkRechecksAccessAndSurvivesAnotherDeferralAndFailedPresentation()
    {
        // Only the snapshot crosses the simulated restart.
        string snapshot = await DeferLinkAsync();
        Assert.DoesNotContain("private", snapshot);
        var routes = ProductRoutes();
        var restored = new DeferredNavigationRequestSerializer(routes,
            DeferredNavigationMetadata.Empty.WithPersistentKey(Step)).Deserialize(snapshot);
        Assert.Equal("/products/42", restored.Uri!.OriginalString);
        Assert.Equal(new NavigationRequestProvenance("links"), restored.Provenance);
        Assert.Equal(RouteMetadata.Empty.With(Step, 3), restored.Metadata);

        var store = new InMemoryDeferredNavigationRequestStore();
        await store.EnqueueAsync(restored, Token);
        var access = new ProductAccess();
        using var subscription = _diagnostics.Subscribe(_events.Add);
        await using var router = ProductRouter(routes, store, access, _presenter, _diagnostics);

        Task ReplayAsync() => DeferredNavigationRequestReplayer.ReplayAsync(store, async (request, token) =>
        {
            await router.NavigateAsync(request, token);
            return true;
        }, Token).AsTask();

        // The redirect succeeds. Acknowledging the old entry must leave the new deferral queued.
        await ReplayAsync();
        var signIn = router.CurrentState;
        Assert.IsType<SignInRoute>(Assert.IsType<StackNode>(signIn.ActiveWindow!.Root).Top.Route);
        Assert.True(await store.HasDeferredRequestsAsync(Token));
        Assert.Equal([RequestPolicyCompleted, RedirectAccepted, RequestPolicyCompleted],
            _events.Where(e => e.Kind is RequestPolicyCompleted or RedirectAccepted).Select(e => e.Kind));
        Assert.Equal(OperationCompleted, _events[^1].Kind);

        access.SignedIn = true;
        var failure = new InvalidOperationException();
        _presenter.Apply = _ => ValueTask.FromException(failure);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(ReplayAsync));
        Assert.Same(signIn, router.CurrentState);
        Assert.Single(router.History);
        Assert.True(await store.HasDeferredRequestsAsync(Token));
        Assert.Equal(OperationFailed, _events[^1].Kind);

        _presenter.Apply = null;
        await ReplayAsync();
        Assert.Equal([restored, restored, restored], access.ProductRequests);
        Assert.Equal("detail", router.CurrentState.ActiveWindowId);
        var entry = Assert.IsType<StackNode>(router.CurrentState.ActiveWindow!.Root).Top;
        Assert.Equal(new ProductRoute("42"), entry.Route);
        Assert.Equal(RouteMetadata.Empty.With(Step, 3), entry.Metadata);
        Assert.Equal(2, router.History.Count);
        Assert.Equal(NavigationRequestSource.AppLink, router.History[^1].Source);
        Assert.Equal(OperationCompleted, _events[^1].Kind);
        Assert.False(await store.HasDeferredRequestsAsync(Token));
    }

    private static async Task<string> DeferLinkAsync()
    {
        var routes = ProductRoutes();
        var store = new InMemoryDeferredNavigationRequestStore();
        await using var router = ProductRouter(routes, store, new ProductAccess(), new Presenter(), new());
        var uri = new Uri("https://private.example/products/42?step=3#private");
        var link = RouterNavigationRequest.FromUri(uri, NavigationRequestSource.AppLink,
            RouteMetadata.Empty.With(new RouteMetadataKey<string>("session"), "private"),
            RouterNavigationDisposition.Canonical, "detail", new NavigationRequestProvenance("links", uri));

        var result = await router.NavigateAsync(link, Token);
        Assert.IsType<SignInRoute>(result.ResolvedRoute);
        await using var lease = await store.AcquireReplayLeaseAsync(Token);
        var deferred = Assert.Single(lease.Requests);
        Assert.Same(link, deferred);
        return new DeferredNavigationRequestSerializer(routes,
            DeferredNavigationMetadata.Empty.WithPersistentKey(Step)).Serialize(deferred);
    }

    private static RouteTable ProductRoutes() => new RouteTableBuilder()
        .Map("/products/{id}", c => new ProductRoute(c.Path("id")), f => f.Path("id", r => r.Id))
        .AddQueryMetadata(Step)
        .Build();

    private static IRouterNavigator ProductRouter(RouteTable routes, IDeferredNavigationRequestStore store,
        ProductAccess access, Presenter presenter, NavigationDiagnostics diagnostics)
    {
        var model = new StackNavigationModelBuilder("main", "catalog")
            .Map<SignInRoute>(_ => "sign-in")
            .Map<ProductRoute>(product => $"product/{product.Id}")
            .Build();
        return RouterNavigatorFactory.Create(routes, new NavigationModelPlanner(model), presenter, new()
        {
            RequestPolicies = [new AccessGateNavigationPolicy(access, store)],
            Diagnostics = diagnostics,
        });
    }

    private sealed record SignInRoute : AppRoute;

    private sealed class ProductAccess : INavigationAccessEvaluator
    {
        public bool SignedIn { get; set; }
        public List<RouterNavigationRequest> ProductRequests { get; } = [];

        public ValueTask<NavigationAccessDecision> EvaluateAsync(NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default)
        {
            if (context.Route is ProductRoute)
            {
                ProductRequests.Add(context.Request);
                if (!SignedIn)
                    return ValueTask.FromResult(NavigationAccessDecision.DeferAndRedirect(new SignInRoute()));
            }

            return ValueTask.FromResult(NavigationAccessDecision.Allow());
        }
    }
}
