namespace AdamE.AppNav.Requests;

/// <summary>
/// The one replay lease of a <see cref="IDeferredNavigationRequestStore"/>: the requests the store held when the
/// lease was taken, in order, and the means to remove each from the store once it has been replayed.
/// </summary>
/// <remarks>
/// <para>
/// Replay goes through <see cref="Requests"/> in order. Before each navigation, it checks
/// <see cref="IsInvalidated"/>. If the check returns true, replay stops. Otherwise, replay navigates and calls
/// <see cref="AcknowledgeAsync"/> for that request when navigation succeeds. An unacknowledged request that
/// remains in the store is available to the next replay.
/// </para>
/// <para>
/// While a lease is held, no other can be taken: a call for one waits, with no limit but its token, so the code
/// that holds a lease must not await another, nor wait for code that does. Disposing the lease ends it and lets the
/// next replay begin; disposing it more than once does nothing more. Always dispose a lease, since one that is
/// never disposed keeps every later replay waiting.
/// </para>
/// <para>
/// Every member of a lease can be called from any thread, and at once, with each other and with the methods of the
/// store, as the store's own methods can: positions can be acknowledged from several threads, and a lease can be
/// disposed while one is.
/// </para>
/// </remarks>
public interface IDeferredNavigationRequestLease : IAsyncDisposable
{
    /// <summary>
    /// Gets the requests the store held when the lease was taken, first deferred first. The list does not change
    /// while the lease is held, whatever is enqueued, acknowledged or cleared, so a position in it keeps naming the
    /// same request.
    /// </summary>
    IReadOnlyList<RouterNavigationRequest> Requests { get; }

    /// <summary>
    /// Gets whether the store was cleared since the lease was taken. Check this property immediately before each
    /// navigation. A result of <see langword="false"/> admits that one request for replay. Its navigation may start
    /// even if <see cref="IDeferredNavigationRequestStore.ClearAsync"/> completes between the check and the call to
    /// navigate. A result of <see langword="true"/> ends this replay and stays true for the rest of the lease.
    /// </summary>
    bool IsInvalidated { get; }

    /// <summary>
    /// Removes a request of the lease from the store, once it has been replayed.
    /// </summary>
    /// <param name="requestIndex">The position of the request in <see cref="Requests"/>.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the call. One that is already cancelled cancels it, and the request is not removed.
    /// </param>
    /// <returns>
    /// A task that completes when the request is no longer in the store. It does nothing when the request is already
    /// gone: acknowledged before, removed by a clear, or deferred again since the lease was taken. A request that was
    /// enqueued since, after a clear or as a new deferral, stays, although it is the same request: the lease removes
    /// only the requests it was given.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="requestIndex"/> is not a position in <see cref="Requests"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The lease was disposed. A lease that has ended removes nothing, even when its disposal and the
    /// acknowledgement are made at once.
    /// </exception>
    ValueTask AcknowledgeAsync(int requestIndex, CancellationToken cancellationToken = default);
}
