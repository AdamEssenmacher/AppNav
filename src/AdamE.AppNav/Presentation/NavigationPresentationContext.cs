using AdamE.AppNav.Leases;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Presentation;

/// <summary>
/// What a presenter is given with a plan: the committed state, the id of the operation and, for a plan that carries
/// out a reconciliation, that reconciliation. A router also supplies access to leases for the target entries.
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
/// <see cref="Reconciliation"/> is the reconciliation the plan carries out, the same one a presenter reported, for a
/// plan of the kind <see cref="Planning.NavigationPlanKind.Reconcile"/> that was made from one. It says which
/// report the plan is for, which the target state of the plan cannot always say: two reports can have the same
/// target state. For a plan of another kind it is <see langword="null"/>. A context does not hold the plan, and so
/// cannot check the two against each other: the code that makes a context keeps this rule.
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
        : this(currentState, operationId, null)
    {
    }

    /// <summary>
    /// Initializes a context with the committed state, the id of the operation and the reconciliation the plan
    /// carries out.
    /// </summary>
    /// <param name="currentState">The committed state, which can be <see cref="NavigationState.Empty"/>.</param>
    /// <param name="operationId">
    /// The id of the operation: any text that is not empty and not only white space, kept exactly as given.
    /// </param>
    /// <param name="reconciliation">
    /// The reconciliation the plan carries out, or <see langword="null"/> for a plan that carries out none.
    /// Its <see cref="NavigationReconciliation.BaseState"/> must be the same instance as <paramref name="currentState"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="currentState"/> or <paramref name="operationId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="operationId"/> is empty or only white space, or <paramref name="reconciliation"/> has a
    /// different base state instance. The arguments are checked in order.
    /// </exception>
    public NavigationPresentationContext(
        NavigationState currentState,
        string operationId,
        NavigationReconciliation? reconciliation)
    {
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        if (reconciliation is not null && !ReferenceEquals(currentState, reconciliation.BaseState))
        {
            throw new ArgumentException(
                "The base state of the reconciliation must be the same instance as the current state.",
                nameof(reconciliation));
        }

        CurrentState = currentState;
        OperationId = operationId;
        Reconciliation = reconciliation;
    }

    internal NavigationPresentationContext(NavigationState currentState, string operationId,
        NavigationReconciliation? reconciliation, RouteEntryLeases leases)
        : this(currentState, operationId, reconciliation)
    {
        Leases = leases;
    }

    /// <summary>
    /// Gets access to the target entries' leases during <see cref="INavigationPresenter.ApplyAsync"/>.
    /// The router supplies a fresh scope for each call. A context made with either public constructor has
    /// <see langword="null"/> here. Keep attachments for artifacts that outlive the call.
    /// </summary>
    public RouteEntryLeases? Leases { get; }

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

    /// <summary>
    /// Gets the reconciliation the plan carries out, the same one that was given, or <see langword="null"/> for a
    /// plan that carries out none.
    /// </summary>
    public NavigationReconciliation? Reconciliation { get; }
}
