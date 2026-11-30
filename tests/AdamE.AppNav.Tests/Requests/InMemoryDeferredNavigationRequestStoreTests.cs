using AdamE.AppNav.Requests;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Requests;

// The rules every deferred-request store keeps, tested through the store that keeps requests in memory.
public sealed class InMemoryDeferredNavigationRequestStoreTests
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");

    [Fact]
    public async Task ANewStoreHoldsNothing()
    {
        InMemoryDeferredNavigationRequestStore store = new();

        Assert.False(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
        await using IDeferredNavigationRequestLease lease = await Lease(store);
        Assert.Empty(lease.Requests);
        Assert.False(lease.IsInvalidated);
    }

    // First in, first out: a lease gives the requests in the order they were enqueued.
    [Fact]
    public async Task ALeaseGivesTheRequestsInTheOrderTheyWereEnqueued()
    {
        InMemoryDeferredNavigationRequestStore store = new();
        RouterNavigationRequest[] requests = [Request("c"), Request("a"), Request("b")];
        foreach (RouterNavigationRequest request in requests)
            await store.EnqueueAsync(request, TestContext.Current.CancellationToken);

        Assert.True(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
        await using IDeferredNavigationRequestLease lease = await Lease(store);

        Assert.Equal(3, lease.Requests.Count);
        for (var i = 0; i < 3; i++)
            Assert.Same(requests[i], lease.Requests[i]);
    }

    // Taking a lease removes nothing: a request stays until it is acknowledged, so one that was replayed but not
    // acknowledged is replayed again.
    [Fact]
    public async Task ARequestStaysUntilItIsAcknowledged()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b", "c");

        await using (IDeferredNavigationRequestLease first = await Lease(store))
        {
            await first.AcknowledgeAsync(1, TestContext.Current.CancellationToken);
        }

        Assert.True(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
        await using IDeferredNavigationRequestLease second = await Lease(store);
        Assert.Equal(["a", "c"], Ids(second));
    }

    // The store holds the requests of a lease that is held until each is acknowledged.
    [Fact]
    public async Task TheStoreHoldsTheRequestsOfALeaseUntilTheyAreAcknowledged()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b");
        await using IDeferredNavigationRequestLease lease = await Lease(store);

        Assert.True(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
        await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        Assert.True(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
        await lease.AcknowledgeAsync(1, TestContext.Current.CancellationToken);
        Assert.False(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AcknowledgingEveryRequestEmptiesTheStore()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b");

        await using (IDeferredNavigationRequestLease lease = await Lease(store))
        {
            await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
            await lease.AcknowledgeAsync(1, TestContext.Current.CancellationToken);
        }

        Assert.False(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
    }

    // The list of a lease does not change, so a position keeps naming the same request after others are acknowledged,
    // and acknowledging one twice does nothing more.
    [Fact]
    public async Task TheRequestsOfALeaseDoNotChangeAndAcknowledgingTwiceDoesNothingMore()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b", "c");
        await using IDeferredNavigationRequestLease lease = await Lease(store);

        await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        await lease.AcknowledgeAsync(2, TestContext.Current.CancellationToken);
        await store.EnqueueAsync(Request("d"), TestContext.Current.CancellationToken);

        Assert.Equal(["a", "b", "c"], Ids(lease));
        Assert.Same(lease.Requests, lease.Requests);
        await lease.DisposeAsync();
        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Equal(["b", "d"], Ids(next));
    }

    [Fact]
    public async Task TheRequestsOfALeaseCannotBeChangedThroughTheList()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        await using IDeferredNavigationRequestLease lease = await Lease(store);

        Assert.IsNotType<RouterNavigationRequest[]>(lease.Requests);
        IList<RouterNavigationRequest> list = Assert.IsAssignableFrom<IList<RouterNavigationRequest>>(lease.Requests);
        Assert.True(list.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => list[0] = Request("b"));
    }

    // One of each: a request the store already holds is not added again, whenever it was made, and the one enqueued
    // first is the one kept.
    [Fact]
    public async Task ARequestTheStoreAlreadyHoldsIsNotAddedAgain()
    {
        InMemoryDeferredNavigationRequestStore store = new();
        RouterNavigationRequest first = Request("a", Noon);
        RouterNavigationRequest repeat = Request("a", Noon.AddMinutes(5));
        await store.EnqueueAsync(first, TestContext.Current.CancellationToken);
        await store.EnqueueAsync(Request("b"), TestContext.Current.CancellationToken);

        await store.EnqueueAsync(repeat, TestContext.Current.CancellationToken);
        await store.EnqueueAsync(first, TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease lease = await Lease(store);
        Assert.Equal(["a", "b"], Ids(lease));
        Assert.Same(first, lease.Requests[0]);
    }

    // Requests that differ in any one part but the time are different requests, and both are kept: the window, the
    // disposition, the target, the source, the metadata and the provenance.
    [Fact]
    public async Task RequestsThatDifferInAnyPartButTheTimeAreBothKept()
    {
        InMemoryDeferredNavigationRequestStore store = new();
        RouterNavigationRequest request = Request("a");
        RouterNavigationRequest[] different =
        [
            request.WithWindowId("second"),
            request.WithDisposition(RouterNavigationDisposition.Canonical),
            request.WithTarget(new Uri("/products/a", UriKind.Relative)),
            RouterNavigationRequest.FromRoute(new ProductRoute("a"), NavigationRequestSource.Push, timestamp: Noon),
            request.WithMetadata(RouteMetadata.Empty.With(Campaign, "spring")),
            RouterNavigationRequest.FromRoute(
                new ProductRoute("a"),
                NavigationRequestSource.AppLink,
                provenance: new NavigationRequestProvenance(provider: "branch"),
                timestamp: Noon),
        ];

        await store.EnqueueAsync(request, TestContext.Current.CancellationToken);
        foreach (RouterNavigationRequest other in different)
            await store.EnqueueAsync(other, TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease lease = await Lease(store);
        Assert.Equal(7, lease.Requests.Count);
        Assert.Same(request, lease.Requests[0]);
        for (var i = 0; i < different.Length; i++)
            Assert.Same(different[i], lease.Requests[i + 1]);
    }

    // During a lease, a repeat of a leased request that was already acknowledged is a new request: the store no
    // longer holds the leased one, so the repeat goes after the others, not back to the old place.
    [Fact]
    public async Task ARepeatOfALeasedRequestAlreadyAcknowledgedIsAddedAfterTheOthers()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b");
        RouterNavigationRequest again = Request("a", Noon.AddMinutes(5));

        await using (IDeferredNavigationRequestLease lease = await Lease(store))
        {
            await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
            await store.EnqueueAsync(again, TestContext.Current.CancellationToken);
            await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        }

        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Equal(["b", "a"], Ids(next));
        Assert.Same(again, next.Requests[1]);
    }

    // Once a request has been acknowledged the store no longer holds it, so the same request can be deferred anew.
    [Fact]
    public async Task ARequestCanBeEnqueuedAgainAfterItWasAcknowledged()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        await using (IDeferredNavigationRequestLease lease = await Lease(store))
        {
            await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        }

        await store.EnqueueAsync(Request("a"), TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Equal(["a"], Ids(next));
    }

    // Requests enqueued while a lease is held are kept, but are not part of that lease.
    [Fact]
    public async Task ARequestEnqueuedDuringALeaseIsKeptForTheNext()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        await using IDeferredNavigationRequestLease lease = await Lease(store);

        await store.EnqueueAsync(Request("b"), TestContext.Current.CancellationToken);

        Assert.Equal(["a"], Ids(lease));
        await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        await lease.DisposeAsync();
        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Equal(["b"], Ids(next));
    }

    // Deferred again: a request that is replayed and enqueued once more while its lease is held is a new deferral.
    // Acknowledging the leased one does not remove it, it keeps its place in the queue, and the new request, with
    // its own time, is the one kept.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARequestDeferredAgainDuringItsLeaseSurvivesItsAcknowledgement(bool acknowledge)
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b", "c");
        RouterNavigationRequest again = Request("b", Noon.AddMinutes(5));

        await using (IDeferredNavigationRequestLease lease = await Lease(store))
        {
            await store.EnqueueAsync(again, TestContext.Current.CancellationToken);
            if (acknowledge)
                await lease.AcknowledgeAsync(1, TestContext.Current.CancellationToken);

            Assert.NotSame(again, lease.Requests[1]);
        }

        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Equal(["a", "b", "c"], Ids(next));
        Assert.Same(again, next.Requests[1]);
    }

    // A request deferred again twice during one lease is still one request in the queue.
    [Fact]
    public async Task ARequestDeferredAgainTwiceDuringItsLeaseIsKeptOnce()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        RouterNavigationRequest again = Request("a", Noon.AddMinutes(1));

        await using (IDeferredNavigationRequestLease lease = await Lease(store))
        {
            await store.EnqueueAsync(again, TestContext.Current.CancellationToken);
            await store.EnqueueAsync(Request("a", Noon.AddMinutes(2)), TestContext.Current.CancellationToken);
            await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        }

        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Same(again, Assert.Single(next.Requests));
    }

    // Once a lease is released, a repeat of a request it held and did not acknowledge is an ordinary repeat again.
    [Fact]
    public async Task AfterALeaseIsReleasedARepeatOfItsRequestIsNotAddedAgain()
    {
        InMemoryDeferredNavigationRequestStore store = new();
        RouterNavigationRequest first = Request("a", Noon);
        await store.EnqueueAsync(first, TestContext.Current.CancellationToken);
        await (await Lease(store)).DisposeAsync();

        await store.EnqueueAsync(Request("a", Noon.AddMinutes(5)), TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Same(first, Assert.Single(next.Requests));
    }

    // One replay at a time: a second lease waits for the first to be disposed, and then has what the store holds
    // then.
    [Fact]
    public async Task ASecondLeaseWaitsForTheFirstToBeDisposed()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b");
        IDeferredNavigationRequestLease first = await Lease(store);

        Task<IDeferredNavigationRequestLease> waiting =
            store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken).AsTask();
        await first.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        await store.EnqueueAsync(Request("c"), TestContext.Current.CancellationToken);

        Assert.False(waiting.IsCompleted);
        await first.DisposeAsync();
        await using IDeferredNavigationRequestLease second = await waiting;
        Assert.Equal(["b", "c"], Ids(second));
    }

    // A lease knows of the clears made since it was taken, not of those made while it waited for the lease before it.
    // The store is cleared during the first lease, while the second waits, and a request is then enqueued: the
    // second lease has that request and is not invalidated, so the replay that waited replays it.
    [Fact]
    public async Task ALeaseThatWaitedThroughAClearIsNotInvalidated()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        IDeferredNavigationRequestLease first = await Lease(store);
        Task<IDeferredNavigationRequestLease> waiting =
            store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken).AsTask();

        await store.ClearAsync(TestContext.Current.CancellationToken);
        await store.EnqueueAsync(Request("b"), TestContext.Current.CancellationToken);

        Assert.True(first.IsInvalidated);
        Assert.False(waiting.IsCompleted);
        await first.DisposeAsync();
        await using IDeferredNavigationRequestLease second = await waiting;
        Assert.Equal(["b"], Ids(second));
        Assert.False(second.IsInvalidated);

        await store.ClearAsync(TestContext.Current.CancellationToken);
        Assert.True(second.IsInvalidated);
    }

    // The members of a lease can be called at once: every position is acknowledged from its own thread while others
    // read the lease, and each request is removed exactly once.
    [Fact]
    public async Task ManyThreadsCanAcknowledgeThroughOneLeaseAtOnce()
    {
        InMemoryDeferredNavigationRequestStore store = new();
        const int Count = 400;
        for (var i = 0; i < Count; i++)
            await store.EnqueueAsync(Request("r" + i), TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease lease = await Lease(store);
        await Task.WhenAll(Enumerable.Range(0, Count).Select(index => Task.Run(
            async () =>
            {
                // Every other position is left for the next lease, and each acknowledged one is acknowledged twice.
                if (index % 2 == 0)
                {
                    await lease.AcknowledgeAsync(index, TestContext.Current.CancellationToken);
                    await lease.AcknowledgeAsync(index, TestContext.Current.CancellationToken);
                }

                Assert.False(lease.IsInvalidated);
                Assert.Equal(Count, lease.Requests.Count);
            },
            TestContext.Current.CancellationToken)));

        await lease.DisposeAsync();
        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Equal(
            Enumerable.Range(0, Count).Where(index => index % 2 == 1).Select(index => "r" + index),
            Ids(next));
    }

    [Fact]
    public async Task TheWaitForALeaseCanBeCancelledAndLeavesTheStoreUsable()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        IDeferredNavigationRequestLease first = await Lease(store);
        using var cancellation = new CancellationTokenSource();

        Task<IDeferredNavigationRequestLease> waiting = store.AcquireReplayLeaseAsync(cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        await first.DisposeAsync();
        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Equal(["a"], Ids(next));
    }

    // Disposing a lease more than once releases the store once: the next lease is still the only one.
    [Fact]
    public async Task DisposingALeaseTwiceReleasesTheStoreOnce()
    {
        InMemoryDeferredNavigationRequestStore store = new();
        IDeferredNavigationRequestLease first = await Lease(store);
        await first.DisposeAsync();
        await first.DisposeAsync();

        IDeferredNavigationRequestLease second = await Lease(store);
        Task<IDeferredNavigationRequestLease> third =
            store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken).AsTask();

        Assert.False(third.IsCompleted);
        await second.DisposeAsync();
        await (await third).DisposeAsync();
    }

    [Fact]
    public async Task AcknowledgingThroughADisposedLeaseThrows()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        IDeferredNavigationRequestLease lease = await Lease(store);
        await lease.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(
            async () => await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken));
        Assert.True(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
        Assert.Equal(["a"], Ids(lease));
    }

    // An acknowledgement and the disposal of its lease are made at once, and then the same request is deferred
    // again. Whichever of the two wins, the request deferred after the lease ended is in the store: either the
    // acknowledgement removed the leased one while the lease was held, and the new one is added, or the lease had
    // ended, the acknowledgement removed nothing, and the request the store kept stands for the new one. An
    // acknowledgement that removed the entry after the lease ended would lose it.
    [Fact]
    public async Task AnAcknowledgementRacingWithDisposalNeverLosesARequestDeferredAfterwards()
    {
        for (var round = 0; round < 2000; round++)
        {
            InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
            IDeferredNavigationRequestLease lease = await Lease(store);
            using var start = new ManualResetEventSlim();

            Task acknowledging = Task.Run(async () =>
            {
                start.Wait(TestContext.Current.CancellationToken);
                try
                {
                    await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
                }
                catch (ObjectDisposedException)
                {
                    // The disposal won, and the acknowledgement removed nothing.
                }
            },
            TestContext.Current.CancellationToken);
            Task deferring = Task.Run(async () =>
            {
                start.Wait(TestContext.Current.CancellationToken);
                await lease.DisposeAsync();
                await store.EnqueueAsync(Request("a", Noon.AddMinutes(5)), TestContext.Current.CancellationToken);
            },
            TestContext.Current.CancellationToken);

            start.Set();
            await Task.WhenAll(acknowledging, deferring);

            Assert.True(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken), $"round {round}");
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public async Task AcknowledgingAPositionThatIsNotInTheLeaseThrows(int index)
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b");
        await using IDeferredNavigationRequestLease lease = await Lease(store);

        ArgumentOutOfRangeException exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await lease.AcknowledgeAsync(index, TestContext.Current.CancellationToken));

        Assert.Equal("requestIndex", exception.ParamName);
    }

    // Clearing removes every request and makes the lease that is held say so. Its list is unchanged, and
    // acknowledging through it does nothing.
    [Fact]
    public async Task ClearingEmptiesTheStoreAndInvalidatesTheLeaseHeld()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a", "b");
        await using IDeferredNavigationRequestLease lease = await Lease(store);
        Assert.False(lease.IsInvalidated);

        await store.ClearAsync(TestContext.Current.CancellationToken);

        Assert.True(lease.IsInvalidated);
        Assert.False(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
        Assert.Equal(["a", "b"], Ids(lease));
        await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);
        Assert.False(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
    }

    // A request enqueued after a clear is a new one, even when the lease held one like it: acknowledging the old one
    // does not remove it, and the lease stays invalidated.
    [Fact]
    public async Task ARequestEnqueuedAfterAClearIsKeptThroughTheOldLease()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        RouterNavigationRequest after = Request("a", Noon.AddMinutes(5));

        await using (IDeferredNavigationRequestLease lease = await Lease(store))
        {
            await store.ClearAsync(TestContext.Current.CancellationToken);
            await store.EnqueueAsync(after, TestContext.Current.CancellationToken);
            await lease.AcknowledgeAsync(0, TestContext.Current.CancellationToken);

            Assert.True(lease.IsInvalidated);
        }

        await using IDeferredNavigationRequestLease next = await Lease(store);
        Assert.Same(after, Assert.Single(next.Requests));
        Assert.False(next.IsInvalidated);
    }

    [Fact]
    public async Task ClearingAnEmptyStoreAndWithNoLeaseDoesNothing()
    {
        InMemoryDeferredNavigationRequestStore store = new();

        await store.ClearAsync(TestContext.Current.CancellationToken);
        await store.ClearAsync(TestContext.Current.CancellationToken);

        await using IDeferredNavigationRequestLease lease = await Lease(store);
        Assert.Empty(lease.Requests);
        Assert.False(lease.IsInvalidated);
    }

    [Fact]
    public async Task ANullRequestThrows()
    {
        InMemoryDeferredNavigationRequestStore store = new();

        ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(
            async () => await store.EnqueueAsync(null!, TestContext.Current.CancellationToken));

        Assert.Equal("request", exception.ParamName);
    }

    // A token that is already cancelled cancels the call, which then changes nothing.
    [Fact]
    public async Task ACancelledTokenCancelsEachCallAndChangesNothing()
    {
        InMemoryDeferredNavigationRequestStore store = await StoreWith("a");
        var cancelled = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await store.HasDeferredRequestsAsync(cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await store.EnqueueAsync(Request("b"), cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await store.ClearAsync(cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await store.AcquireReplayLeaseAsync(cancelled));

        await using IDeferredNavigationRequestLease lease = await Lease(store);
        Assert.Equal(["a"], Ids(lease));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await lease.AcknowledgeAsync(0, cancelled));
        Assert.True(await store.HasDeferredRequestsAsync(TestContext.Current.CancellationToken));
    }

    // Many threads enqueue at once, some of them repeats: every different request is kept once and none is lost.
    [Fact]
    public async Task ManyThreadsCanEnqueueAtOnce()
    {
        InMemoryDeferredNavigationRequestStore store = new();
        const int Threads = 8;
        const int Each = 200;

        await Task.WhenAll(Enumerable.Range(0, Threads).Select(thread => Task.Run(async () =>
        {
            for (var i = 0; i < Each; i++)
            {
                // Half of what each thread enqueues is shared with every other thread, and half is its own.
                string id = i % 2 == 0 ? $"shared-{i}" : $"own-{thread}-{i}";
                await store.EnqueueAsync(Request(id), TestContext.Current.CancellationToken);
            }
        })));

        await using IDeferredNavigationRequestLease lease = await Lease(store);
        Assert.Equal((Each / 2) + (Threads * Each / 2), lease.Requests.Count);
        Assert.Equal(lease.Requests.Count, Ids(lease).Distinct().Count());
    }

    private static async Task<InMemoryDeferredNavigationRequestStore> StoreWith(params string[] ids)
    {
        InMemoryDeferredNavigationRequestStore store = new();
        foreach (string id in ids)
            await store.EnqueueAsync(Request(id), TestContext.Current.CancellationToken);

        return store;
    }

    private static async Task<IDeferredNavigationRequestLease> Lease(IDeferredNavigationRequestStore store)
    {
        return await store.AcquireReplayLeaseAsync(TestContext.Current.CancellationToken);
    }

    // A request for the product with an id, made at noon unless another time is given.
    private static RouterNavigationRequest Request(string id, DateTimeOffset? timestamp = null)
    {
        return RouterNavigationRequest.FromRoute(
            new ProductRoute(id),
            NavigationRequestSource.AppLink,
            timestamp: timestamp ?? Noon);
    }

    // The product ids of the requests of a lease, in order.
    private static string[] Ids(IDeferredNavigationRequestLease lease)
    {
        return [.. lease.Requests.Select(request => ((ProductRoute)request.Route!).Id)];
    }
}
