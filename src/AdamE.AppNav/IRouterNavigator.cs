using AdamE.AppNav.Back;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav;

/// <summary>
/// Owns the committed state of one navigation surface and runs one operation at a time.
/// Create a router with <see cref="RouterNavigatorFactory.Create"/>.
/// </summary>
/// <remarks>
/// The router accepts concurrent calls. Each property returns an immutable snapshot, but a commit can fall
/// between two reads. Disposing the router closes it to new requests and waits for accepted operations,
/// including those still queued, without cancelling them. Repeated disposal waits for the same work.
/// After the queue drains, disposal retires and waits for all route-entry leases, including earlier retirements.
/// Release native attachments before awaiting disposal or in response to retirement. Disposal propagates the
/// first failed lease's error, combined in an <see cref="AggregateException"/> with any unsubscribe error.
/// The router listens for presenter reports until disposal starts. The latest waiting report takes priority
/// over queued requests. Failures are reported through diagnostics and leave the committed state unchanged.
/// State and history remain readable. The host retains ownership of all supplied dependencies.
/// A callback running within an operation must never wait for another operation or disposal on the same router.
/// </remarks>
public interface IRouterNavigator : IAsyncDisposable
{
    /// <summary>
    /// Gets the latest committed state, or the initial state until the first commit.
    /// </summary>
    NavigationState CurrentState { get; }

    /// <summary>
    /// Gets the retained summaries of successful commits, oldest first.
    /// </summary>
    IReadOnlyList<NavigationHistoryEntry> History { get; }

    /// <summary>
    /// Queues a request for a route or URI and commits the plan once the presenter succeeds.
    /// </summary>
    /// <param name="request">The request to transform, resolve, check against policies and plan.</param>
    /// <param name="cancellationToken">
    /// Cancels a waiting request and is passed to each callback. A presenter that succeeds despite cancellation
    /// causes the navigation to commit.
    /// </param>
    /// <returns>The committed result. A failure propagates and leaves state and history unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The request source is reserved for host Back or reconciliation.</exception>
    /// <exception cref="ObjectDisposedException">The router has started disposal.</exception>
    /// <exception cref="OperationCanceledException">The operation observed cancellation.</exception>
    /// <exception cref="InvalidOperationException">
    /// A URI could not be resolved, redirects looped or exceeded the limit, or a callback returned an invalid
    /// request or plan.
    /// </exception>
    Task<NavigationResult> NavigateAsync(RouterNavigationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Queues one logical Back from the state current when its turn begins.</summary>
    /// <param name="windowId">The requested window, or <see langword="null"/> for the active window.</param>
    /// <param name="source">An app command (the default) or <see cref="NavigationRequestSource.HostBack"/>.</param>
    /// <param name="expectedModalEntryId">
    /// When supplied, the requested window's top modal must still have this route entry id when the turn
    /// begins. Otherwise the router consumes the Back without planning or presenting.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the wait and is passed to callbacks. Successful presentation wins over late cancellation.
    /// </param>
    /// <returns>Only <see cref="BackNavigationStatus.Unhandled"/> lets the host apply its root behavior.</returns>
    /// <exception cref="ArgumentException">A supplied id is empty or only white space.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The source is neither an app command nor host Back.</exception>
    /// <exception cref="ObjectDisposedException">The router has started disposal.</exception>
    /// <exception cref="OperationCanceledException">The operation observed cancellation.</exception>
    /// <exception cref="InvalidOperationException">The navigator returned a plan of another kind.</exception>
    Task<BackNavigationResult> BackAsync(
        string? windowId = null,
        NavigationRequestSource source = NavigationRequestSource.InAppCommand,
        string? expectedModalEntryId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues presentation of the entire state current when the turn begins. Call this after attaching
    /// or recreating a surface to show the initial or latest state. No request or planner runs.
    /// </summary>
    /// <remarks>
    /// State and history remain unchanged. On failure the presenter restores what the surface showed
    /// before the call, which can be empty or stale. The host decides when to retry.
    /// </remarks>
    /// <param name="cancellationToken">
    /// Cancels the wait and is passed to the presenter. Successful presentation wins over late cancellation.
    /// </param>
    /// <returns>A task that completes when presentation succeeds or propagates the failure.</returns>
    /// <exception cref="ObjectDisposedException">The router has started disposal.</exception>
    /// <exception cref="OperationCanceledException">The operation observed cancellation.</exception>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
