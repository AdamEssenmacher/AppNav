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
}
