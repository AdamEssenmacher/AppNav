using AdamE.AppNav.Requests;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Requests;

public sealed class DeferredNavigationReplayAdmissionTests
{
    [Fact(Timeout = 30_000)]
    public async Task ClearingAfterAdmissionLetsOnlyTheAdmittedRequestNavigateAndPreservesItsReplacement()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        InMemoryDeferredNavigationRequestStore store = new();
        RouterNavigationRequest first = RouterNavigationRequest.FromRoute(
            new ProductRoute("a"), NavigationRequestSource.AppLink, timestamp: DateTimeOffset.UnixEpoch);
        RouterNavigationRequest second = first.WithTarget(new ProductRoute("b"));
        RouterNavigationRequest replacement = RouterNavigationRequest.FromRoute(
            new ProductRoute("a"), NavigationRequestSource.AppLink, timestamp: first.Timestamp.AddMinutes(1));
        await store.EnqueueAsync(first, token);
        await store.EnqueueAsync(second, token);

        var firstCheck = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        List<int> acknowledged = [];
        var observedStore = new ObservedStore(store, invalidated =>
        {
            if (firstCheck.TrySetResult(invalidated))
                resume.Wait(token);
        }, index =>
        {
            acknowledged.Add(index);
            return ValueTask.CompletedTask;
        });

        List<RouterNavigationRequest> navigated = [];
        Task replay = Task.Run(async () => await DeferredNavigationRequestReplayer.ReplayAsync(
            observedStore, (request, _) =>
            {
                Assert.Empty(acknowledged);
                navigated.Add(request);
                return ValueTask.FromResult(true);
            }, token), token);
        try
        {
            // If replay exits without checking the lease, fail here instead of waiting for a check forever.
            Assert.Same(firstCheck.Task, await Task.WhenAny(firstCheck.Task, replay).WaitAsync(token));
            Assert.False(await firstCheck.Task);
            Assert.Empty(navigated);
            await store.ClearAsync(token);
            await store.EnqueueAsync(replacement, token);
        }
        finally
        {
            resume.Set();
            await replay;
        }

        Assert.Same(first, Assert.Single(navigated));
        Assert.Equal([0], acknowledged);
        await using IDeferredNavigationRequestLease next = await store.AcquireReplayLeaseAsync(token);
        Assert.Same(replacement, Assert.Single(next.Requests));
    }

    [Fact(Timeout = 30_000)]
    public async Task AFailedAcknowledgementStopsReplayBeforeTheNextNavigationAndReleasesTheLease()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        InMemoryDeferredNavigationRequestStore store = new();
        RouterNavigationRequest first = RouterNavigationRequest.FromRoute(new ProductRoute("a"), NavigationRequestSource.AppLink);
        RouterNavigationRequest second = first.WithTarget(new ProductRoute("b"));
        await store.EnqueueAsync(first, token);
        await store.EnqueueAsync(second, token);

        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var acknowledgement = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observedStore = new ObservedStore(store, onCheck: null, index =>
        {
            started.TrySetResult(index);
            return new ValueTask(acknowledgement.Task);
        });
        List<RouterNavigationRequest> navigated = [];
        Task replay = DeferredNavigationRequestReplayer.ReplayAsync(observedStore, (request, _) =>
        {
            navigated.Add(request);
            return ValueTask.FromResult(true);
        }, token).AsTask();

        Assert.Same(started.Task, await Task.WhenAny(started.Task, replay).WaitAsync(token));
        Assert.Equal(0, await started.Task);
        Task<IDeferredNavigationRequestLease> waitingLease = store.AcquireReplayLeaseAsync(token).AsTask();
        var failure = new InvalidOperationException("Acknowledgement failed.");
        try
        {
            Assert.Same(first, Assert.Single(navigated));
            Assert.False(replay.IsCompleted);
            Assert.False(waitingLease.IsCompleted);
        }
        finally
        {
            acknowledgement.SetException(failure);
        }

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => replay.WaitAsync(token));
        Assert.Same(failure, thrown);
        Assert.Same(first, Assert.Single(navigated));
        await using IDeferredNavigationRequestLease next = await waitingLease;
        Assert.Equal([first, second], next.Requests);
    }

    private sealed class ObservedStore(
        IDeferredNavigationRequestStore store,
        Action<bool>? onCheck,
        Func<int, ValueTask> beforeAcknowledge) : IDeferredNavigationRequestStore
    {
        public async ValueTask<IDeferredNavigationRequestLease> AcquireReplayLeaseAsync(
            CancellationToken cancellationToken = default) =>
            new ObservedLease(await store.AcquireReplayLeaseAsync(cancellationToken), onCheck, beforeAcknowledge);

        public ValueTask<bool> HasDeferredRequestsAsync(CancellationToken cancellationToken = default) =>
            store.HasDeferredRequestsAsync(cancellationToken);

        public ValueTask EnqueueAsync(RouterNavigationRequest request, CancellationToken cancellationToken = default) =>
            store.EnqueueAsync(request, cancellationToken);

        public ValueTask ClearAsync(CancellationToken cancellationToken = default) =>
            store.ClearAsync(cancellationToken);
    }

    private sealed class ObservedLease(
        IDeferredNavigationRequestLease lease,
        Action<bool>? onCheck,
        Func<int, ValueTask> beforeAcknowledge) : IDeferredNavigationRequestLease
    {
        public IReadOnlyList<RouterNavigationRequest> Requests => lease.Requests;

        public bool IsInvalidated
        {
            get
            {
                bool invalidated = lease.IsInvalidated;
                // Pause after reading the real lease. A clear during the pause cannot change the value already read.
                onCheck?.Invoke(invalidated);
                return invalidated;
            }
        }

        public async ValueTask AcknowledgeAsync(int requestIndex, CancellationToken cancellationToken = default)
        {
            await beforeAcknowledge(requestIndex);
            await lease.AcknowledgeAsync(requestIndex, cancellationToken);
        }

        public ValueTask DisposeAsync() => lease.DisposeAsync();
    }
}
