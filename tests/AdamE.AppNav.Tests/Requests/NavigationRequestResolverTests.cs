using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;
using Keys = AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;

namespace AdamE.AppNav.Tests.Requests;

public sealed class NavigationRequestResolverTests
{
    private const string OperationId = "operation-1";
    private const string Secret = "private-4c89";
    private const string Template = "/products/{id}";
    private static readonly RouteMetadataKey<int> Step = new("step");
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteTable Products = new RouteTableBuilder()
        .Map(Template, c => new ProductRoute(c.Path("id")))
        .AddQueryMetadata(Step)
        .Build();

    [Fact]
    public void AnUnmappedTypedRouteNeedsNoMatchAndKeepsItsInstanceAfterAnEqualTarget()
    {
        var diagnostics = new NavigationDiagnostics(NavigationDiagnosticDataMode.Full);
        List<NavigationDiagnosticEvent> events = [];
        using var subscription = diagnostics.Subscribe(events.Add);
        using var operation = diagnostics.BeginOperation(OperationId);
        var resolver = new NavigationRequestResolver(Products, new ProductRoute("fallback"));
        var route = new SettingsRoute();
        var request = RouterNavigationRequest.FromRoute(route, NavigationRequestSource.Test,
            RouteMetadata.Empty.With(Step, 1));

        var resolved = resolver.Resolve(request, operation);
        var changed = request.WithTarget(new SettingsRoute()).WithMetadata(RouteMetadata.Empty.With(Step, 2));
        var updated = resolved.WithSameTargetRequest(changed);

        Assert.Same(request, resolved.Request);
        Assert.Same(route, resolved.Route);
        Assert.Same(request.Metadata, resolved.Metadata);
        Assert.False(resolved.UsedFallback);
        Assert.NotSame(route, changed.Route);
        Assert.Same(changed, updated.Request);
        Assert.Same(route, updated.Route);
        Assert.Same(changed.Metadata, updated.Metadata);
        Assert.False(updated.UsedFallback);
        Assert.Empty(events);
    }

    [Theory]
    [InlineData(NavigationDiagnosticDataMode.Safe)]
    [InlineData(NavigationDiagnosticDataMode.Full)]
    public void OnlyAnEqualKeyOverridesTheLinkAndRemovingItRestoresTheValueWithoutMatchingAgain(
        NavigationDiagnosticDataMode mode)
    {
        int calls = 0;
        var table = new RouteTableBuilder()
            .Map(Template, c =>
            {
                calls++;
                return new ProductRoute(c.Path("id"));
            })
            .AddQueryMetadata(Step)
            .AddQueryMetadata(Campaign)
            .Build();
        var diagnostics = new NavigationDiagnostics(mode);
        List<NavigationDiagnosticEvent> events = [];
        using var subscription = diagnostics.Subscribe(events.Add);
        using var operation = diagnostics.BeginOperation(OperationId);
        var carried = RouteMetadata.Empty.With(new RouteMetadataKey<int>("step"), 9)
            .With(new RouteMetadataKey<string>("step"), "text")
            .With(new RouteMetadataKey<int>("Step"), 10);
        var request = Link($"/products/{Secret}?step=3&campaign=spring", carried);

        var resolved = new NavigationRequestResolver(table).Resolve(request, operation);
        var policy = new NavigationRequestPolicyContext(resolved.Request, resolved.Route, resolved.Metadata,
            NavigationState.Empty, OperationId);

        Assert.Same(request, policy.Request);
        Assert.Null(policy.Request.Route);
        Assert.Same(carried, policy.Request.Metadata);
        Assert.Equal(new ProductRoute(Secret), policy.Route);
        Assert.Equal(carried.With(Campaign, "spring"), policy.Metadata);
        Assert.False(resolved.UsedFallback);

        var changed = policy.Request.WithMetadata(carried.Without(Step)).WithWindowId("other");
        var updated = resolved.WithSameTargetRequest(changed);
        var planning = new NavigationPlanningContext(updated.Request, updated.Route, updated.Metadata,
            NavigationState.Empty, OperationId);

        Assert.Same(changed, planning.Request);
        Assert.Same(policy.Route, planning.Route);
        Assert.Equal(changed.Metadata.With(Step, 3).With(Campaign, "spring"), planning.Metadata);
        Assert.Equal(1, calls);
        AssertEvents(events, mode, request, RouteMatched,
            (Keys.RouteType, typeof(ProductRoute).FullName!), (Keys.RouteTemplate, Template));
    }

    [Fact]
    public void AConstraintThatDeclinesThePathCanSubscribeInTimeToSeeFallback()
    {
        var diagnostics = new NavigationDiagnostics();
        List<NavigationDiagnosticEvent> events = [];
        IDisposable? subscription = null;
        var table = new RouteTableBuilder()
            .AddConstraint("custom", _ =>
            {
                subscription = diagnostics.Subscribe(events.Add);
                return false;
            })
            .Map("/products/{id:custom}", c => new ProductRoute(c.Path("id")))
            .Build();
        using var operation = diagnostics.BeginOperation(OperationId);
        var fallback = new SettingsRoute();

        var resolved = new NavigationRequestResolver(table, fallback).Resolve(Link("/products/1"), operation);
        subscription?.Dispose();

        Assert.True(resolved.UsedFallback);
        Assert.Same(fallback, resolved.Route);
        var selected = Assert.Single(events);
        Assert.Equal(RouteFallbackSelected, selected.Kind);
        Assert.Equal(OperationId, selected.OperationId);
    }

    [Fact]
    public void CombiningAndReplacingEntriesNeverComparesOrHashesTheirValues()
    {
        var key = new RouteMetadataKey<Value>("token");
        var link = new Value();
        var carried = new Value();
        var table = new RouteTableBuilder()
            .Map(Template, c => new ProductRoute(c.Path("id")))
            .AddValueCodec<Value>((string _, out Value? value) =>
            {
                value = link;
                return true;
            }, _ => "token")
            .AddQueryMetadata(key)
            .Build();
        using var operation = new NavigationDiagnostics().BeginOperation(OperationId);
        var request = Link("/products/1?token=a", RouteMetadata.Empty.With(key, carried));

        var resolved = new NavigationRequestResolver(table).Resolve(request, operation);
        var updated = resolved.WithSameTargetRequest(request.WithMetadata(RouteMetadata.Empty.With(Step, 2)));

        Assert.True(resolved.Metadata.TryGet(key, out var first));
        Assert.Same(carried, first);
        Assert.True(updated.Metadata.TryGet(key, out var second));
        Assert.Same(link, second);
    }

    [Theory]
    [InlineData(NavigationDiagnosticDataMode.Safe)]
    [InlineData(NavigationDiagnosticDataMode.Full)]
    public void NoTemplateUsesTheFallbackWithOnlyTheMetadataOfTheCurrentRequest(NavigationDiagnosticDataMode mode)
    {
        var diagnostics = new NavigationDiagnostics(mode);
        List<NavigationDiagnosticEvent> events = [];
        using var subscription = diagnostics.Subscribe(events.Add);
        using var operation = diagnostics.BeginOperation(OperationId);
        var fallback = new SettingsRoute();
        var request = Link($"/{Secret}?step=3", RouteMetadata.Empty.With(Campaign, "spring"));

        var resolved = new NavigationRequestResolver(Products, fallback).Resolve(request, operation);
        var changed = request.WithMetadata(RouteMetadata.Empty);
        var updated = resolved.WithSameTargetRequest(changed);

        Assert.True(resolved.UsedFallback);
        Assert.Same(request, resolved.Request);
        Assert.Same(fallback, resolved.Route);
        Assert.Equal(request.Metadata, resolved.Metadata);
        Assert.True(updated.UsedFallback);
        Assert.Same(changed, updated.Request);
        Assert.Same(fallback, updated.Route);
        Assert.Equal(RouteMetadata.Empty, updated.Metadata);
        AssertEvents(events, mode, request, RouteFallbackSelected,
            (Keys.RouteType, typeof(SettingsRoute).FullName!), (Keys.RouteDiagnosticCode, RouteDiagnosticCodes.NotMatched));
    }

    [Theory]
    [InlineData(NavigationDiagnosticDataMode.Safe)]
    [InlineData(NavigationDiagnosticDataMode.Full)]
    public void NoTemplateWithoutAFallbackFailsWithNotMatched(NavigationDiagnosticDataMode mode)
    {
        var diagnostics = new NavigationDiagnostics(mode);
        List<NavigationDiagnosticEvent> events = [];
        using var subscription = diagnostics.Subscribe(events.Add);
        using var operation = diagnostics.BeginOperation(OperationId);
        var request = Link($"/{Secret}");

        var error = Assert.Throws<RouteResolutionException>(
            () => new NavigationRequestResolver(Products).Resolve(request, operation));

        Assert.Equal(RouteDiagnosticCodes.NotMatched, error.Code);
        Assert.DoesNotContain(Secret, error.Message);
        AssertEvents(events, mode, request, RouteNotMatched,
            (Keys.RouteDiagnosticCode, RouteDiagnosticCodes.NotMatched));
    }

    [Theory]
    [InlineData(true, NavigationDiagnosticDataMode.Safe)]
    [InlineData(true, NavigationDiagnosticDataMode.Full)]
    [InlineData(false, NavigationDiagnosticDataMode.Safe)]
    [InlineData(false, NavigationDiagnosticDataMode.Full)]
    public void AnInvalidValueFailsDespiteAFallbackAndARequestOverride(
        bool invalidQuery, NavigationDiagnosticDataMode mode)
    {
        var diagnostics = new NavigationDiagnostics(mode);
        List<NavigationDiagnosticEvent> events = [];
        using var subscription = diagnostics.Subscribe(events.Add);
        using var operation = diagnostics.BeginOperation(OperationId);
        var table = invalidQuery ? Products : new RouteTableBuilder()
            .Map<ProductRoute>(Template, _ => throw new RouteValueException(Secret, Secret)).Build();
        var resolver = new NavigationRequestResolver(table, new SettingsRoute());
        var request = Link($"/products/{Secret}?step={Secret}", RouteMetadata.Empty.With(Step, 3));

        var error = Assert.Throws<RouteResolutionException>(() => resolver.Resolve(request, operation));

        Assert.Equal(RouteDiagnosticCodes.ValueInvalid, error.Code);
        Assert.DoesNotContain(Secret, error.Message);
        AssertEvents(events, mode, request, RouteMatchingFailed,
            (Keys.RouteDiagnosticCode, RouteDiagnosticCodes.ValueInvalid), (Keys.RouteTemplate, Template));
    }

    [Theory]
    [InlineData("constraint")]
    [InlineData("codec")]
    [InlineData("create")]
    public void ApplicationExceptionsEscapeUnchangedEvenWithAFallbackAndAThrowingObserver(string origin)
    {
        Exception error = origin switch
        {
            "constraint" => new RouteValueException(Secret, Secret),
            "codec" => new InvalidDataException(Secret),
            _ => new OperationCanceledException(Secret),
        };
        var table = new RouteTableBuilder()
            .AddConstraint("custom", _ => origin == "constraint" ? throw error : true)
            .Map("/products/{id:custom}", c => origin == "create" ? throw error : new ProductRoute(c.Path("id")))
            .AddValueCodec<Value>((string _, out Value? value) =>
                throw (origin == "codec" ? error : new InvalidOperationException()), _ => "token")
            .AddQueryMetadata(new RouteMetadataKey<Value>("token"))
            .Build();
        var diagnostics = new NavigationDiagnostics(NavigationDiagnosticDataMode.Full);
        List<NavigationDiagnosticEvent> events = [];
        using var hostile = diagnostics.Subscribe(_ => throw new InvalidOperationException());
        using var subscription = diagnostics.Subscribe(events.Add);
        using var operation = diagnostics.BeginOperation(OperationId);
        var resolver = new NavigationRequestResolver(table, new SettingsRoute());
        var request = Link($"/products/{Secret}?token={Secret}");

        Assert.Same(error, Record.Exception(() => resolver.Resolve(request, operation)));
        Assert.Equal([RouteMatchingStarted, DiagnosticObserverFailed, RouteMatchingFailed, DiagnosticObserverFailed],
            events.Select(e => e.Kind));
        AssertEvents([events[0], events[2]], diagnostics.DataMode, request, RouteMatchingFailed,
            (Keys.ExceptionType, error.GetType().FullName!));
    }

    private static RouterNavigationRequest Link(string path, RouteMetadata? metadata = null) =>
        RouterNavigationRequest.FromUri(new Uri(path, UriKind.Relative), NavigationRequestSource.AppLink, metadata);

    private static void AssertEvents(List<NavigationDiagnosticEvent> events, NavigationDiagnosticDataMode mode,
        RouterNavigationRequest request, NavigationDiagnosticEventKind outcome, params (string Key, string Value)[] data)
    {
        Assert.Equal([RouteMatchingStarted, outcome], events.Select(e => e.Kind));
        Assert.All(events, e =>
        {
            Assert.Equal(OperationId, e.OperationId);
            Assert.DoesNotContain(Secret, e.Message);
        });
        if (mode == NavigationDiagnosticDataMode.Full)
        {
            Assert.Single(events[0].Data);
            Assert.Equal(request.Uri!.OriginalString, events[0].Data[Keys.Uri]);
        }
        else
        {
            Assert.Empty(events[0].Data);
        }

        Assert.Equal(data.Length, events[1].Data.Count);
        foreach (var (key, value) in data)
            Assert.Equal(value, events[1].Data[key]);
    }

    private sealed class Value
    {
        public override bool Equals(object? obj) => throw new InvalidOperationException();
        public override int GetHashCode() => throw new InvalidOperationException();
    }
}
