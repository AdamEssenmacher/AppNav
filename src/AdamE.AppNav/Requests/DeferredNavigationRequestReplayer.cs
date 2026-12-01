namespace AdamE.AppNav.Requests;

/// <summary>
/// Replays deferred navigation requests in the order the store received them.
/// </summary>
public static class DeferredNavigationRequestReplayer
{
    /// <summary>
    /// Takes one replay lease, calls <paramref name="navigateAsync"/> for each admitted request, and acknowledges
    /// each successful navigation before going on to the next request.
    /// </summary>
    /// <param name="store">The store that holds the deferred requests.</param>
    /// <param name="navigateAsync">
    /// Navigates to a request. Return <see langword="true"/> when navigation succeeds. Returning
    /// <see langword="false"/> leaves the request unacknowledged and replay continues with the next request.
    /// </param>
    /// <param name="cancellationToken">
    /// Replay checks this token before each request and passes it to lease acquisition, navigation and acknowledgement.
    /// </param>
    /// <returns>A task that represents replay, including disposal of its lease.</returns>
    /// <remarks>
    /// The callback can run on a different thread from the caller, so it must dispatch any thread-affine UI work
    /// to the UI thread.
    /// The callback runs while the lease is held. Awaiting another replay of the same store from the callback
    /// would wait for its own lease. Reading <see cref="IDeferredNavigationRequestLease.IsInvalidated"/> as
    /// <see langword="false"/> admits one request. If the store is then cleared, that navigation can still start
    /// and succeed. Its acknowledgement applies to the original entry, and the next admission check ends the replay.
    /// An exception from navigation or the store ends replay. If lease disposal also throws, the caller receives
    /// the disposal exception. Otherwise the original exception propagates. The next replay can retry a queued
    /// entry whose navigation succeeded before cancellation interrupted acknowledgement.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="store"/> or <paramref name="navigateAsync"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Replay observes cancellation before checking the lease for the next request, or lease acquisition,
    /// navigation or acknowledgement reports cancellation.
    /// </exception>
    public static async ValueTask ReplayAsync(
        IDeferredNavigationRequestStore store,
        Func<RouterNavigationRequest, CancellationToken, ValueTask<bool>> navigateAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(navigateAsync);

        IDeferredNavigationRequestLease lease = await store.AcquireReplayLeaseAsync(cancellationToken).ConfigureAwait(false);
        await using (lease.ConfigureAwait(false))
        {
            IReadOnlyList<RouterNavigationRequest> requests = lease.Requests;
            for (var i = 0; i < requests.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RouterNavigationRequest request = requests[i];
                if (lease.IsInvalidated)
                    break;

                if (await navigateAsync(request, cancellationToken).ConfigureAwait(false))
                    await lease.AcknowledgeAsync(i, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
