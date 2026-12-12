using System.Threading.Tasks.Sources;
using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Policies;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Microsoft.Extensions.Logging;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;
using Keys = AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;

namespace AdamE.AppNav.Tests.Requests;

public sealed class NavigationRequestPipelineTests
{
    private const string OperationId = "operation-1";
    private const string Secret = "private-4c89";
    private static readonly RouteMetadataKey<int> Step = new("step");
    private static readonly RouteTable Products = new RouteTableBuilder()
        .Map("/products/{id}", c => new ProductRoute(c.Path("id")))
        .AddQueryMetadata(Step)
        .Build();

    private readonly NavigationState _state = new([]);
    private readonly List<NavigationDiagnosticEvent> _events = [];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SameTargetChangesFlowInOrderAndRemovingAnOverrideRevealsTheQueryWithoutRematching()
    {
        var request = Link("/products/1?step=3");
        var marked = request.WithWindowId("second");
        var overridden = marked.WithMetadata(RouteMetadata.Empty.With(Step, 9));
        var cleared = overridden.WithTarget(new Uri(request.Uri!.OriginalString, UriKind.Relative))
            .WithMetadata(RouteMetadata.Empty);
        var final = cleared.WithDisposition(RouterNavigationDisposition.ReplaceCurrent);
        var mark = new SingleUseResult(marked);
        var clear = new SingleUseResult(cleared);
        AppRoute? matched = null;
        List<INavigationRequestTransformer> transformers =
        [
            new Transformer((c, token) =>
            {
                Assert.Same(request, c.Request);
                Assert.Same(_state, c.CurrentState);
                Assert.Equal(OperationId, c.OperationId);
                Assert.Equal(Token, token);
                return new ValueTask<RouterNavigationRequest>(mark, 0);
            }),
            new Transformer((c, _) =>
            {
                Assert.Same(marked, c.Request);
                Assert.Null(c.Request.Route);
                Assert.Same(RouteMetadata.Empty, c.Request.Metadata);
                return ValueTask.FromResult(overridden);
            }),
        ];
        List<INavigationRequestPolicy> policies =
        [
            new Policy((c, token) =>
            {
                Assert.Same(overridden, c.Request);
                Assert.Same(_state, c.CurrentState);
                Assert.Equal(OperationId, c.OperationId);
                Assert.Equal(Token, token);
                Assert.Equal(overridden.Metadata, c.Metadata);
                matched = c.Route;
                return new ValueTask<RouterNavigationRequest>(clear, 0);
            }),
            new Policy((c, _) =>
            {
                Assert.Same(cleared, c.Request);
                Assert.Same(matched, c.Route);
                Assert.Equal(RouteMetadata.Empty.With(Step, 3), c.Metadata);
                return ValueTask.FromResult(final);
            }),
        ];
        var pipeline = new NavigationRequestPipeline(new(Products), transformers, policies, 0);
        transformers.Clear();
        policies.Clear();

        var result = await RunAsync(pipeline, request, Token);

        Assert.Same(final, result.Request);
        Assert.Equal(new ProductRoute("1"), result.Route);
        Assert.Same(matched, result.Route);
        Assert.Equal(RouteMetadata.Empty.With(Step, 3), result.Metadata);
        Assert.False(result.UsedFallback);
        Assert.Equal([RequestTransformStarted, RequestTransformCompleted, RequestTransformStarted,
            RequestTransformCompleted, RouteMatchingStarted, RouteMatched, RequestPolicyStarted,
            RequestPolicyCompleted, RequestPolicyStarted, RequestPolicyCompleted], _events.Select(e => e.Kind));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RedirectsShareOneLimitAndRestartAtTheFirstTransformer(int limit)
    {
        var old = Link("/old");
        var link = old.WithTarget(new Uri("/products/1?step=3", UriKind.Relative));
        List<RouterNavigationRequest> transformed = [];
        List<NavigationRequestPolicyContext> applied = [];
        var pipeline = new NavigationRequestPipeline(new(Products),
        [
            new Transformer((c, _) =>
            {
                transformed.Add(c.Request);
                return ValueTask.FromResult(c.Request);
            }),
            new Transformer((c, _) => ValueTask.FromResult(c.Request == old ? link : c.Request)),
        ],
        [
            new Policy((c, _) =>
            {
                applied.Add(c);
                return ValueTask.FromResult(c.Request);
            }),
            new Policy((c, _) => ValueTask.FromResult(c.Request.Uri is null
                ? c.Request : c.Request.WithTarget(c.Route))),
        ], limit);

        if (limit < 2)
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(pipeline, old, Token));
            Assert.Contains("limit", error.Message);
            Assert.Equal(limit == 0 ? RequestTransformCompleted : RequestPolicyCompleted, _events[^2].Kind);
            Assert.Equal(RedirectLimitExceeded, _events[^1].Kind);
            Assert.Equal(limit + 1, transformed.Count);
            Assert.Equal(limit, applied.Count);
        }
        else
        {
            var result = await RunAsync(pipeline, old, Token);
            Assert.Equal([old, link, result.Request], transformed);
            Assert.Equal([link, result.Request], applied.Select(c => c.Request));
            Assert.Equal(RouteMetadata.Empty.With(Step, 3), applied[0].Metadata);
            Assert.Same(applied[0].Route, result.Request.Route);
            Assert.Same(RouteMetadata.Empty, result.Metadata);
        }
        Assert.All(_events, e => Assert.Equal(OperationId, e.OperationId));
    }

    [Theory]
    [InlineData(false, 1, NavigationDiagnosticDataMode.Full)]
    [InlineData(false, 2, NavigationDiagnosticDataMode.Safe)]
    [InlineData(true, 1, NavigationDiagnosticDataMode.Safe)]
    [InlineData(true, 2, NavigationDiagnosticDataMode.Full)]
    public async Task RedirectsReportOnlyTheStepTypeAndAnyFailureType(
        bool policy, int limit, NavigationDiagnosticDataMode mode)
    {
        var original = Link("/products/" + Secret).WithWindowId(Secret);
        var other = original.WithTarget(new ProductRoute(Secret));
        RouterNavigationRequest Swap(RouterNavigationRequest request) => request == original ? other : original;
        var pipeline = new NavigationRequestPipeline(new(Products),
            policy ? [] : [new Transformer((c, _) => ValueTask.FromResult(Swap(c.Request)))],
            policy ? [new Policy((c, _) => ValueTask.FromResult(Swap(c.Request)))] : [], limit);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(pipeline, original, Token, mode));

        // The return to the original target also exceeds the limit when only one redirect was allowed.
        Assert.Contains(limit == 1 ? "limit" : "loop", error.Message);
        var redirects = _events.Where(e => e.Phase == NavigationDiagnosticPhase.Redirect).ToArray();
        Assert.Equal([RedirectAccepted, limit == 1 ? RedirectLimitExceeded : RedirectLoopDetected],
            redirects.Select(e => e.Kind));
        Assert.All(redirects, e =>
        {
            Assert.Equal(OperationId, e.OperationId);
            Assert.DoesNotContain(Secret, e.Message);
            Assert.Equal((policy ? typeof(Policy) : typeof(Transformer)).FullName,
                e.Data[policy ? Keys.PolicyType : Keys.RequestTransformerType]);
        });
        Assert.Equal(LogLevel.Information, redirects[0].Severity);
        Assert.Single(redirects[0].Data);
        Assert.Equal(LogLevel.Error, redirects[1].Severity);
        Assert.Equal(2, redirects[1].Data.Count);
        Assert.Equal(error.GetType().FullName, redirects[1].Data[Keys.ExceptionType]);
    }

    [Theory]
    [InlineData("https://SHOP.example/products/1#one")]
    [InlineData("https://shop.example/products/1#two")]
    public async Task EvenAChangeHiddenByUriEqualsRedirectsAndReturningToTheOriginalTextLoops(string next)
    {
        var original = new Uri("https://shop.example/products/1#one");
        var other = new Uri(next);
        Assert.Equal(original, other);
        var request = RouterNavigationRequest.FromUri(original, NavigationRequestSource.AppLink);
        var pipeline = new NavigationRequestPipeline(new(Products),
            [new Transformer((c, _) => ValueTask.FromResult(c.Request.WithTarget(other)))],
            [new Policy((c, _) => ValueTask.FromResult(c.Request.WithTarget(new Uri(original.OriginalString))
                .WithWindowId("another")))], 4);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(pipeline, request, Token));

        Assert.Contains("loop", error.Message);
        Assert.Equal([RequestTransformStarted, RequestTransformCompleted, RedirectAccepted,
            RequestTransformStarted, RequestTransformCompleted, RouteMatchingStarted, RouteMatched,
            RequestPolicyStarted, RequestPolicyCompleted, RedirectLoopDetected], _events.Select(e => e.Kind));
    }

    [Fact]
    public async Task RedirectsSkipLaterCallbacksAndCannotRevisitEvenAnIntermediateTypedTarget()
    {
        var request = Link("/old");
        var pipeline = new NavigationRequestPipeline(new(Products),
        [
            new Transformer((c, _) => ValueTask.FromResult(c.Request.Uri is null
                ? c.Request : c.Request.WithTarget(new ProductRoute("1")))),
            new Transformer((c, _) =>
            {
                Assert.Null(c.Request.Uri);
                return ValueTask.FromResult(c.Request);
            }),
        ],
        [
            new Policy((c, _) => ValueTask.FromResult(c.Route is ProductRoute
                ? c.Request.WithTarget(new SettingsRoute())
                : c.Request.WithTarget(new ProductRoute("1")).WithWindowId("other"))),
            new Policy((_, _) => throw new InvalidDataException()),
        ], 3);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(pipeline, request, Token));

        Assert.Contains("loop", error.Message);
        Assert.Equal(5, _events.Count(e => e.Kind == RequestTransformCompleted));
        Assert.Equal(2, _events.Count(e => e.Kind == RequestPolicyCompleted));
    }

    [Fact]
    public async Task EqualTypedTargetsKeepTheResolvedInstanceAndAcceptEqualArrivalValues()
    {
        var request = RouterNavigationRequest.FromRoute(new SettingsRoute(), NavigationRequestSource.Test,
            provenance: new(provider: Secret), timestamp: DateTimeOffset.UnixEpoch);
        var changed = RouterNavigationRequest.FromRoute(new SettingsRoute(), request.Source,
            RouteMetadata.Empty.With(Step, 4), provenance: new(provider: Secret),
            timestamp: request.Timestamp.ToOffset(TimeSpan.FromHours(3)));
        var pipeline = new NavigationRequestPipeline(new(Products), [],
            [new Policy((_, _) => ValueTask.FromResult(changed))], 0);

        var result = await RunAsync(pipeline, request, Token);

        Assert.Same(changed, result.Request);
        Assert.Same(changed.Metadata, result.Metadata);
        Assert.Same(request.Route, result.Route);
        Assert.NotSame(changed.Route, result.Route);
        Assert.Equal([RequestPolicyStarted, RequestPolicyCompleted], _events.Select(e => e.Kind));
    }

    [Fact]
    public async Task AFallbackSurvivesAnUpdateWithOnlyTheNewRequestMetadata()
    {
        var fallback = new SettingsRoute();
        var request = Link("/missing?step=3").WithMetadata(RouteMetadata.Empty.With(Step, 5));
        var pipeline = new NavigationRequestPipeline(new(Products, fallback), [],
            [new Policy((c, _) => ValueTask.FromResult(c.Request.WithMetadata(RouteMetadata.Empty)))], 0);

        var result = await RunAsync(pipeline, request, Token);

        Assert.True(result.UsedFallback);
        Assert.Same(fallback, result.Route);
        Assert.Same(RouteMetadata.Empty, result.Metadata);
        Assert.Equal([RouteMatchingStarted, RouteFallbackSelected, RequestPolicyStarted, RequestPolicyCompleted],
            _events.Select(e => e.Kind));
    }

    [Theory]
    [InlineData(false, "null")]
    [InlineData(false, "source")]
    [InlineData(false, "timestamp")]
    [InlineData(false, "provenance")]
    [InlineData(true, "null")]
    [InlineData(true, "source")]
    [InlineData(true, "timestamp")]
    [InlineData(true, "provenance")]
    public async Task InvalidReturnsFailTheStepBeforeAnyRedirect(bool policy, string change)
    {
        var request = RouterNavigationRequest.FromRoute(new ProductRoute(Secret), NavigationRequestSource.Test,
            provenance: new(provider: Secret));
        var invalid = change == "null" ? null : RouterNavigationRequest.FromRoute(new SettingsRoute(),
            change == "source" ? NavigationRequestSource.Push : request.Source,
            timestamp: change == "timestamp" ? request.Timestamp.AddTicks(1) : request.Timestamp,
            provenance: change == "provenance" ? null : request.Provenance);
        var pipeline = SingleStep(policy, _ => ValueTask.FromResult(invalid!));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(pipeline, request, Token));

        Assert.DoesNotContain(Secret, error.Message);
        AssertStep(policy, error);
    }

    [Theory]
    [InlineData(false, false, NavigationDiagnosticDataMode.Safe)]
    [InlineData(false, true, NavigationDiagnosticDataMode.Safe)]
    [InlineData(true, false, NavigationDiagnosticDataMode.Safe)]
    [InlineData(true, true, NavigationDiagnosticDataMode.Safe)]
    [InlineData(false, false, NavigationDiagnosticDataMode.Full)]
    [InlineData(false, true, NavigationDiagnosticDataMode.Full)]
    [InlineData(true, false, NavigationDiagnosticDataMode.Full)]
    [InlineData(true, true, NavigationDiagnosticDataMode.Full)]
    public async Task CallbackExceptionsEscapeUnchangedWithoutReportingPrivateData(
        bool policy, bool synchronous, NavigationDiagnosticDataMode mode)
    {
        var request = RouterNavigationRequest.FromRoute(new ProductRoute(Secret), NavigationRequestSource.Test);
        var error = new InvalidDataException(Secret);
        var pipeline = SingleStep(policy, _ => synchronous
            ? throw error : ValueTask.FromException<RouterNavigationRequest>(error));

        Assert.Same(error, await Record.ExceptionAsync(() => RunAsync(pipeline, request, Token, mode)));

        AssertStep(policy, error);
    }

    [Fact]
    public async Task MetadataEqualityCanFailAfterAMatchBeforeThePolicyStarts()
    {
        var error = new InvalidDataException(Secret);
        var metadata = RouteMetadata.Empty.With(new RouteMetadataKey<ThrowingValue>("key"), new ThrowingValue(error));
        var request = Link("/products/1?step=3").WithMetadata(metadata);
        var pipeline = SingleStep(true, _ => throw new InvalidOperationException());

        Assert.Same(error, await Record.ExceptionAsync(() => RunAsync(pipeline, request, Token)));

        Assert.Equal([RouteMatchingStarted, RouteMatched], _events.Select(e => e.Kind));
    }

    [Fact]
    public async Task ComparingTargetsCanFailAfterTheTransformerCompleted()
    {
        var error = new InvalidDataException(Secret);
        var request = RouterNavigationRequest.FromRoute(new ThrowingRoute(error), NavigationRequestSource.Test);
        var pipeline = SingleStep(false, _ => ValueTask.FromResult(request.WithTarget(new ThrowingRoute(error))));

        Assert.Same(error, await Record.ExceptionAsync(() => RunAsync(pipeline, request, Token)));

        AssertStep(false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationBeforeTheRunSkipsTheStepButCancellationAtStartedReachesIt(bool atStart)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var diagnostics = new NavigationDiagnostics();
        using var subscription = diagnostics.Subscribe(e =>
        {
            _events.Add(e);
            if (e.Kind == RequestTransformStarted)
                source.Cancel();
        });
        using var operation = diagnostics.BeginOperation(OperationId);
        var request = Link("/products/1");
        var pipeline = SingleStep(false, token =>
        {
            Assert.True(token.IsCancellationRequested);
            return ValueTask.FromResult(request);
        });
        if (!atStart)
            source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await pipeline.RunAsync(request, _state, operation, source.Token));

        if (atStart)
            AssertStep(false);
        else
            Assert.Empty(_events);
    }

    [Theory]
    [InlineData(RequestTransformCompleted)]
    [InlineData(RedirectAccepted)]
    public async Task CancellationAtACompletedStepOrAnAcceptedRedirectStopsBeforeTheNextPass(
        NavigationDiagnosticEventKind cancelAt)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var diagnostics = new NavigationDiagnostics();
        using var subscription = diagnostics.Subscribe(e =>
        {
            _events.Add(e);
            if (e.Kind == cancelAt)
                source.Cancel();
        });
        using var operation = diagnostics.BeginOperation(OperationId);
        var request = Link("/old");
        var pipeline = new NavigationRequestPipeline(new(Products),
            [new Transformer((c, _) => ValueTask.FromResult(c.Request.WithTarget(new SettingsRoute())))], [], 1);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await pipeline.RunAsync(request, _state, operation, source.Token));

        Assert.Equal(cancelAt, _events[^1].Kind);
        Assert.Single(_events, e => e.Kind == RequestTransformStarted);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CancellationDuringACallbackStopsTheRunEvenIfTheCallbackReturns(bool policy, bool observes)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var request = RouterNavigationRequest.FromRoute(new SettingsRoute(), NavigationRequestSource.Test);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pipeline = SingleStep(policy, async token =>
        {
            Assert.Equal(source.Token, token);
            await resume.Task.WaitAsync(Token);
            if (observes)
                token.ThrowIfCancellationRequested();
            return request.WithTarget(new ProductRoute(Secret));
        });

        var pending = RunAsync(pipeline, request, source.Token);
        Assert.False(pending.IsCompleted);
        source.Cancel();
        resume.SetResult();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);

        Assert.Equal(source.Token, error.CancellationToken);
        AssertStep(policy, observes ? error : null);
    }

    [Fact(Timeout = 30_000)]
    public async Task OverlappingRunsHaveIndependentRedirectHistoryAndBudgets()
    {
        using var first = new NavigationDiagnostics().BeginOperation("first");
        using var second = new NavigationDiagnostics().BeginOperation("second");
        var request = Link("/old");
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pipeline = new NavigationRequestPipeline(new(Products),
        [
            new Transformer(async (c, token) =>
            {
                if (c.Request.Uri is not null)
                    return c.Request.WithTarget(new SettingsRoute());
                if (c.OperationId == "first")
                    await resume.Task.WaitAsync(token);
                return c.Request.WithWindowId(c.OperationId);
            }),
        ], [], 1);

        var cancellationToken = TestContext.Current.CancellationToken;
        var pending = pipeline.RunAsync(request, _state, first, cancellationToken).AsTask();
        Assert.False(pending.IsCompleted);
        try
        {
            var result = await pipeline.RunAsync(request, _state, second, cancellationToken);
            Assert.Equal("second", result.Request.WindowId);
        }
        finally
        {
            resume.SetResult();
        }
        Assert.Equal("first", (await pending).Request.WindowId);
    }

    [Fact]
    public async Task TheGateKeepsTheOriginalRequestEvenWhenNoRedirectIsAllowed()
    {
        var store = new InMemoryDeferredNavigationRequestStore();
        var gate = new AccessGateNavigationPolicy(new DeferToSettings(), store);
        var pipeline = new NavigationRequestPipeline(new(Products), [], [gate], 0);
        var request = Link("/products/1?step=3");

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(pipeline, request, Token));

        await using var lease = await store.AcquireReplayLeaseAsync(Token);
        Assert.Same(request, Assert.Single(lease.Requests));
        Assert.Equal([RouteMatchingStarted, RouteMatched, RequestPolicyStarted, RequestPolicyCompleted,
            RedirectLimitExceeded], _events.Select(e => e.Kind));
    }

    [Fact]
    public void InvalidStepsAndNegativeLimitsAreRejectedAtConstruction()
    {
        var resolver = new NavigationRequestResolver(Products);
        Assert.Throws<ArgumentException>("transformers", () => new NavigationRequestPipeline(resolver, [null!], [], 0));
        Assert.Throws<ArgumentException>("policies", () => new NavigationRequestPipeline(resolver, [], [null!], 0));
        Assert.Throws<ArgumentOutOfRangeException>("redirectLimit",
            () => new NavigationRequestPipeline(resolver, [], [], -1));
    }

    private static RouterNavigationRequest Link(string path) =>
        RouterNavigationRequest.FromUri(new Uri(path, UriKind.Relative), NavigationRequestSource.AppLink);

    private static NavigationRequestPipeline SingleStep(bool policy,
        Func<CancellationToken, ValueTask<RouterNavigationRequest>> run) =>
        new(new(Products), policy ? [] : [new Transformer((_, token) => run(token))],
            policy ? [new Policy((_, token) => run(token))] : [], 0);

    private async Task<ResolvedNavigationRequest> RunAsync(NavigationRequestPipeline pipeline,
        RouterNavigationRequest request, CancellationToken token,
        NavigationDiagnosticDataMode mode = NavigationDiagnosticDataMode.Safe)
    {
        var diagnostics = new NavigationDiagnostics(mode);
        using var subscription = diagnostics.Subscribe(_events.Add);
        using var operation = diagnostics.BeginOperation(OperationId);
        return await pipeline.RunAsync(request, _state, operation, token);
    }

    private void AssertStep(bool policy, Exception? failure = null)
    {
        var started = policy ? RequestPolicyStarted : RequestTransformStarted;
        var completed = policy ? RequestPolicyCompleted : RequestTransformCompleted;
        var failed = policy ? RequestPolicyFailed : RequestTransformFailed;
        Assert.Equal([started, failure is null ? completed : failed], _events.Select(e => e.Kind));
        Assert.All(_events, e =>
        {
            Assert.Equal(OperationId, e.OperationId);
            Assert.DoesNotContain(Secret, e.Message);
            Assert.Equal((policy ? typeof(Policy) : typeof(Transformer)).FullName,
                e.Data[policy ? Keys.PolicyType : Keys.RequestTransformerType]);
            Assert.Equal(e.Kind == failed ? 2 : 1, e.Data.Count);
        });
        Assert.Equal(LogLevel.Debug, _events[0].Severity);
        Assert.Equal(failure is null ? LogLevel.Information : LogLevel.Error, _events[1].Severity);
        if (failure is not null)
            Assert.Equal(failure.GetType().FullName, _events[1].Data[Keys.ExceptionType]);
    }

    private sealed class Transformer(
        Func<NavigationRequestTransformContext, CancellationToken, ValueTask<RouterNavigationRequest>> run)
        : INavigationRequestTransformer
    {
        public ValueTask<RouterNavigationRequest> TransformAsync(NavigationRequestTransformContext context,
            CancellationToken cancellationToken = default) => run(context, cancellationToken);
    }

    private sealed class Policy(
        Func<NavigationRequestPolicyContext, CancellationToken, ValueTask<RouterNavigationRequest>> run)
        : INavigationRequestPolicy
    {
        public ValueTask<RouterNavigationRequest> ApplyAsync(NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default) => run(context, cancellationToken);
    }

    private sealed class DeferToSettings : INavigationAccessEvaluator
    {
        public ValueTask<NavigationAccessDecision> EvaluateAsync(NavigationRequestPolicyContext context,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(NavigationAccessDecision.DeferAndRedirect(new SettingsRoute()));
    }

    private sealed class ThrowingValue(Exception error)
    {
        public override bool Equals(object? obj) => throw error;
        public override int GetHashCode() => 0;
    }

    private sealed class SingleUseResult(RouterNavigationRequest request) : IValueTaskSource<RouterNavigationRequest>
    {
        private bool _consumed;

        public RouterNavigationRequest GetResult(short token)
        {
            Assert.False(_consumed);
            _consumed = true;
            return request;
        }

        public ValueTaskSourceStatus GetStatus(short token) => ValueTaskSourceStatus.Succeeded;

        public void OnCompleted(Action<object?> continuation, object? state, short token,
            ValueTaskSourceOnCompletedFlags flags) => throw new NotSupportedException();
    }

    private sealed record ThrowingRoute(Exception Error) : AppRoute
    {
        public bool Equals(ThrowingRoute? other) => throw Error;
        public override int GetHashCode() => 0;
    }
}
