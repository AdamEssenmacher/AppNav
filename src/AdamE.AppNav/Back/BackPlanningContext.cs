using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Back;

/// <summary>The state and operation details given to a Back navigator.</summary>
public sealed class BackPlanningContext
{
    /// <summary>Makes a context for one Back.</summary>
    /// <param name="currentState">The complete state before the Back, possibly empty.</param>
    /// <param name="source">
    /// <see cref="NavigationRequestSource.InAppCommand"/> for an app command or
    /// <see cref="NavigationRequestSource.HostBack"/> for a host action.
    /// </param>
    /// <param name="operationId">The id that ties the operation to its diagnostics.</param>
    /// <param name="windowId">The requested window id, or <see langword="null"/> for the active window.</param>
    /// <exception cref="ArgumentNullException">The state or operation id is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The source is neither an app command nor host Back.</exception>
    /// <exception cref="ArgumentException">An id is empty or consists entirely of white space.</exception>
    public BackPlanningContext(
        NavigationState currentState,
        NavigationRequestSource source,
        string operationId,
        string? windowId = null)
    {
        ArgumentNullException.ThrowIfNull(currentState);
        if (source is not (NavigationRequestSource.InAppCommand or NavigationRequestSource.HostBack))
        {
            throw new ArgumentOutOfRangeException(nameof(source), source, "Back must come from the app or the host.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        if (windowId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(windowId);
        }

        CurrentState = currentState;
        Source = source;
        OperationId = operationId;
        WindowId = windowId;
    }

    /// <summary>Gets the complete state the Back starts from.</summary>
    public NavigationState CurrentState { get; }

    /// <summary>Gets whether the app or the host started the Back.</summary>
    public NavigationRequestSource Source { get; }

    /// <summary>Gets the id of the operation.</summary>
    public string OperationId { get; }

    /// <summary>
    /// Gets the window id as requested, even if absent from the state, or <see langword="null"/> for the active window.
    /// </summary>
    public string? WindowId { get; }
}
