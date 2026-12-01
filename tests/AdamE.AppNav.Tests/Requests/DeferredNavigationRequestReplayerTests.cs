using AdamE.AppNav.Requests;
using Xunit;

namespace AdamE.AppNav.Tests.Requests;

public sealed class DeferredNavigationRequestReplayerTests
{
    [Fact]
    public async Task ReplayNavigatesInOrderAndLeavesOnlyRequestsThatDidNotNavigate()
    {
        RouterNavigationRequest first = Request("first");
        RouterNavigationRequest second = Request("second");
        RouterNavigationRequest third = Request("third");
        InMemoryDeferredNavigationRequestStore store = await StoreWith(first, second, third);
        List<RouterNavigationRequest> attempted = [];
        CancellationToken token = TestContext.Current.CancellationToken;

        await DeferredNavigationRequestReplayer.ReplayAsync(store, (request, navigationToken) =>
        {
            Assert.Equal(token, navigationToken);
            attempted.Add(request);
            return ValueTask.FromResult(request != second);
        }, token);

        Assert.Equal([first, second, third], attempted);
        await AssertQueued(store, second);
    }

    [Fact]
    public async Task AFailedNavigationTaskStopsReplayAndReleasesTheLease()
    {
        RouterNavigationRequest first = Request("first");
        RouterNavigationRequest second = Request("second");
        RouterNavigationRequest third = Request("third");
        InMemoryDeferredNavigationRequestStore store = await StoreWith(first, second, third);
        List<RouterNavigationRequest> attempted = [];
        var failure = new InvalidOperationException();

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await DeferredNavigationRequestReplayer.ReplayAsync(store, (request, _) =>
            {
                attempted.Add(request);
                return request == second ? ValueTask.FromException<bool>(failure) : ValueTask.FromResult(true);
            }, TestContext.Current.CancellationToken));

        Assert.Same(failure, thrown);
        Assert.Equal([first, second], attempted);
        await AssertQueued(store, second, third);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationDuringNavigationReleasesTheLeaseAndLeavesUnacknowledgedRequests(bool navigated)
    {
        RouterNavigationRequest first = Request("first");
        RouterNavigationRequest second = Request("second");
        InMemoryDeferredNavigationRequestStore store = await StoreWith(first, second);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        List<RouterNavigationRequest> attempted = [];

        OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await DeferredNavigationRequestReplayer.ReplayAsync(store, async (request, token) =>
            {
                Assert.Equal(cancellation.Token, token);
                attempted.Add(request);
                await cancellation.CancelAsync();
                return navigated;
            }, cancellation.Token));

        Assert.Equal(cancellation.Token, thrown.CancellationToken);
        Assert.Same(first, Assert.Single(attempted));
        await AssertQueued(store, first, second);
    }

    [Fact]
    public async Task ReplayRequiresAStoreAndANavigationCallback()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ArgumentNullException>("store", async () =>
            await DeferredNavigationRequestReplayer.ReplayAsync(null!, (_, _) => ValueTask.FromResult(true), token));
        InMemoryDeferredNavigationRequestStore store = new();
        await Assert.ThrowsAsync<ArgumentNullException>("navigateAsync", async () =>
            await DeferredNavigationRequestReplayer.ReplayAsync(store, null!, token));
    }

    private static RouterNavigationRequest Request(string path) =>
        RouterNavigationRequest.FromUri(new Uri(path, UriKind.Relative), NavigationRequestSource.AppLink);

    private static async Task<InMemoryDeferredNavigationRequestStore> StoreWith(
        params RouterNavigationRequest[] requests)
    {
        InMemoryDeferredNavigationRequestStore store = new();
        foreach (RouterNavigationRequest request in requests)
            await store.EnqueueAsync(request, TestContext.Current.CancellationToken);

        return store;
    }

    private static async Task AssertQueued(
        InMemoryDeferredNavigationRequestStore store,
        params RouterNavigationRequest[] requests)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await using IDeferredNavigationRequestLease next = await store.AcquireReplayLeaseAsync(timeout.Token);
        Assert.Equal(requests, next.Requests);
    }
}
