namespace AdamE.AppNav.Requests;

/// <summary>
/// Keeps navigation requests that cannot be carried out yet, such as a link that arrived before the user signed in,
/// so that they can be replayed later, in the order they were deferred.
/// </summary>
/// <remarks>
/// <para>
/// A store is a queue with these rules, which every implementation keeps:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <b>First in, first out.</b> Requests are replayed in the order they were enqueued.
/// </description>
/// </item>
/// <item>
/// <description>
/// <b>One of each.</b> Enqueueing a request the store already holds keeps one, so deferring the same request again
/// does not make the queue grow. Whether two requests are the same is judged on what the store keeps of them: a store
/// that keeps whole requests compares with <see cref="RouterNavigationRequest.EquivalenceComparer"/>, and one that
/// keeps less, as a store that writes requests to disk can, compares what it keeps, so that a request read back and
/// a repeat of it are the same.
/// </description>
/// </item>
/// <item>
/// <description>
/// <b>One replay at a time.</b> <see cref="AcquireReplayLeaseAsync"/> gives a lease with the requests then in the
/// store, and waits while another lease is held. Requests enqueued while a lease is held are kept, but are not part
/// of that lease. A lease is not reentrant: the wait ends only when the lease that is held is disposed or the
/// token is cancelled, so code that a replay runs, such as a handler of a replayed navigation, must not await
/// another lease, or both wait forever; and a lease that is never disposed keeps every later replay waiting. When
/// several callers wait, which of them gets the next lease is not specified.
/// </description>
/// </item>
/// <item>
/// <description>
/// <b>At least once.</b> Taking a lease removes nothing: a request stays in the store until its lease acknowledges
/// it, so one that was replayed and not acknowledged is replayed again. How long a request is kept is as long as
/// the store's storage lasts: a store that writes requests somewhere durable keeps them through the end of the
/// process, and replays again a request whose acknowledgement the process did not live to make; a store that keeps
/// them in memory loses them all when the process ends.
/// </description>
/// </item>
/// <item>
/// <description>
/// <b>Deferred again.</b> A request enqueued while a lease holds the same request, and that leased request is
/// still in the queue, as one that is replayed and deferred once more is, counts as a new deferral, and is the one
/// exception to keeping the request the store already holds: the new request takes the leased one's place in the
/// queue, so that the order of the queue does not change, acknowledging the leased one does not remove it, and it
/// is there for the next replay. That happens once for a leased request. The request now in its place was not
/// given to the lease, so a further repeat during the same lease is an ordinary repeat, and the store keeps the
/// first new deferral. And when the leased request has already been acknowledged, the store no longer holds it,
/// so a repeat is added after the others like any new request.
/// </description>
/// </item>
/// <item>
/// <description>
/// <b>Clearing.</b> <see cref="ClearAsync"/> removes every request, at any time, and makes a lease that is held
/// report <see cref="IDeferredNavigationRequestLease.IsInvalidated"/>. A request enqueued after a clear is a new
/// one, even when the lease that is still held has the same request: an acknowledgement through that lease, as one
/// for a navigation that was already running makes, does not remove it. So a lease names the requests it was
/// given, not whatever request in the store looks the same.
/// </description>
/// </item>
/// </list>
/// <para>
/// Every method can be called from any thread, and at once.
/// </para>
/// <para>
/// Every method of a store, and <see cref="IDeferredNavigationRequestLease.AcknowledgeAsync"/> of its lease, takes
/// a token. A call whose token is already cancelled is cancelled and changes nothing: no request is added, removed
/// or cleared, and no lease is taken. Awaiting it throws <see cref="OperationCanceledException"/>.
/// </para>
/// </remarks>
public interface IDeferredNavigationRequestStore
{
    /// <summary>
    /// Says whether the store holds any request, those of a lease that is held and not yet acknowledged included.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the call.</param>
    /// <returns><see langword="true"/> when the store holds at least one request.</returns>
    ValueTask<bool> HasDeferredRequestsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a request after those the store holds, unless it already holds the same request. Then the store keeps
    /// the one it holds, except when that one was given to the lease now held: the new request then takes its place
    /// in the queue, as a new deferral that the lease's acknowledgement does not remove.
    /// </summary>
    /// <param name="request">The request to keep.</param>
    /// <param name="cancellationToken">A token that cancels the call.</param>
    /// <returns>A task that completes when the request is kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    ValueTask EnqueueAsync(RouterNavigationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the one replay lease of the store, with the requests the store holds now, waiting while another lease is
    /// held. The wait has no limit but the token, and a lease is not reentrant: do not await this from code that runs
    /// while a lease is held and that the holder waits for.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the call, the wait for another lease included.</param>
    /// <returns>
    /// The lease. Taking it removes nothing from the store. Dispose it to let the next replay begin.
    /// </returns>
    ValueTask<IDeferredNavigationRequestLease> AcquireReplayLeaseAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every request from the store, those of a lease that is held included. A request enqueued afterwards
    /// is a new one, which an acknowledgement through that lease does not remove.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the call.</param>
    /// <returns>A task that completes when the store is empty.</returns>
    ValueTask ClearAsync(CancellationToken cancellationToken = default);
}
