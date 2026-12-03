using AdamE.AppNav.State;

namespace AdamE.AppNav.Presentation;

/// <summary>
/// What a presenter is given with a plan: the committed state and the id of the operation.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CurrentState"/> is the committed state: the state the app is in until the plan has been carried out.
/// It is the state the router last committed, which is not always a state the presenter drew: the state a router
/// starts with is committed without a presenter having shown it, so the current state of the first plan can be one
/// that the surface has never shown, and a state that was committed by a reconciliation is one the user made on the
/// surface, which the presenter only took over. Later too the surface need not show the current state: the user
/// can have changed the surface since, and the host can have recreated what it shows, as a host that makes its
/// native artifacts anew does before it asks for a refresh. So a presenter works out a change from what its surface
/// shows, and does not take the current state for it. For a plan of the kind
/// <see cref="Planning.NavigationPlanKind.Reconcile"/> it is the state the user's change was reported from, and the
/// surface shows the target state of the plan in its place. For one of the kind
/// <see cref="Planning.NavigationPlanKind.Refresh"/> it equals the target state of the plan, and the surface can
/// show less than it, or nothing.
/// </para>
/// <para>
/// A context is a class, not a record, so there is no <see langword="with"/> expression to copy it. It is immutable,
/// and safe to share across threads as far as its state is. It is compared by reference: two contexts made from the
/// same parts are different contexts. Its <see cref="object.ToString"/> prints only the full name of its type, and
/// the exceptions its constructor raises contain no part of it.
/// </para>
/// </remarks>
public sealed class NavigationPresentationContext
{
    /// <summary>
    /// Initializes a context with the committed state and the id of the operation.
    /// </summary>
    /// <param name="currentState">The committed state, which can be <see cref="NavigationState.Empty"/>.</param>
    /// <param name="operationId">
    /// The id of the operation: any text that is not empty and not only white space, kept exactly as given.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="currentState"/> or <paramref name="operationId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="operationId"/> is empty or only white space. The state is checked first.
    /// </exception>
    public NavigationPresentationContext(NavigationState currentState, string operationId)
    {
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);

        CurrentState = currentState;
        OperationId = operationId;
    }

    /// <summary>
    /// Gets the committed state: the state the app is in until the plan has been carried out. It can be
    /// <see cref="NavigationState.Empty"/>, whose <see cref="NavigationState.ActiveWindow"/> is
    /// <see langword="null"/>.
    /// </summary>
    public NavigationState CurrentState { get; }

    /// <summary>
    /// Gets the id of the operation, exactly as it was given. It is for what is recorded of the operation, such as
    /// diagnostics, and is no part of what is shown.
    /// </summary>
    public string OperationId { get; }
}
