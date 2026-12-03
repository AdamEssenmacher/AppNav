using AdamE.AppNav.State;

namespace AdamE.AppNav.Presentation;

/// <summary>
/// What a presenter reports when the user has changed the navigation surface directly: the state the change started
/// from, and the state the surface now shows.
/// </summary>
/// <remarks>
/// <para>
/// A presenter changes its surface only while it carries out a plan, but the user can change it between plans, as
/// by a swipe back or by tapping a tab. The surface then shows a state the router has not committed. The presenter
/// reports it with a reconciliation, by raising <see cref="INavigationPresenter.ReconciliationRequested"/>, so that
/// the router can take that state as the state the app is in.
/// </para>
/// <para>
/// <see cref="BaseState"/> is the state the change is reported from: the target state of the last plan the
/// presenter carried out, of whatever kind. A presenter gives that state itself, the same one, and not a state it
/// made anew to equal it. It is how a router tells whether the reconciliation is still about the state the app is
/// in, or comes too late. The target state of a reconciliation is not a state to report from until the router has
/// given it back as a plan and the presenter has carried that plan out.
/// </para>
/// <para>
/// <see cref="TargetState"/> is the whole state the surface now shows, with everything the user has changed since
/// the base state, whether the presenter reported it before or not. A presenter makes it from the base state with
/// the methods that make a changed copy, keeping what the user did not change, so that the entries that are still
/// shown keep their ids.
/// </para>
/// <para>
/// A reconciliation is a class, not a record, so there is no <see langword="with"/> expression to copy it. It is
/// immutable, and safe to share across threads as far as its states are. It is compared by reference: two
/// reconciliations made from the same parts are different reconciliations. Its <see cref="object.ToString"/> prints
/// only the full name of its type, and the messages of the exceptions its constructors raise contain neither the
/// reason nor any part of a state; the one for a source that is not a source gives the number that was passed.
/// </para>
/// </remarks>
public sealed class NavigationReconciliation
{
    /// <summary>
    /// Initializes a reconciliation with no reason.
    /// </summary>
    /// <param name="baseState">
    /// The state the change is reported from: the target state of the last plan the presenter carried out.
    /// </param>
    /// <param name="targetState">The state the navigation surface now shows.</param>
    /// <param name="source">What the user did.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="baseState"/> or <paramref name="targetState"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="source"/> is not a value of <see cref="NavigationReconciliationSource"/>. The arguments are
    /// checked in order.
    /// </exception>
    public NavigationReconciliation(
        NavigationState baseState,
        NavigationState targetState,
        NavigationReconciliationSource source)
        : this(baseState, targetState, source, null)
    {
    }

    /// <summary>
    /// Initializes a reconciliation with every part.
    /// </summary>
    /// <param name="baseState">
    /// The state the change is reported from: the target state of the last plan the presenter carried out.
    /// </param>
    /// <param name="targetState">
    /// The state the navigation surface now shows. It can equal <paramref name="baseState"/>, and can be
    /// <see cref="NavigationState.Empty"/>.
    /// </param>
    /// <param name="source">What the user did.</param>
    /// <param name="reason">
    /// A short text for diagnostics that says what happened, or <see langword="null"/> for none. Diagnostics may
    /// write it as it is, so it must be fixed words: it must not contain a value of a route, of metadata or of a
    /// link. It becomes the reason of the plan that carries the reconciliation out.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="baseState"/> or <paramref name="targetState"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="source"/> is not a value of <see cref="NavigationReconciliationSource"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="reason"/> is empty or only white space. The arguments are checked in order, and no message
    /// contains the reason or any part of a state.
    /// </exception>
    public NavigationReconciliation(
        NavigationState baseState,
        NavigationState targetState,
        NavigationReconciliationSource source,
        string? reason)
    {
        ArgumentNullException.ThrowIfNull(baseState);
        ArgumentNullException.ThrowIfNull(targetState);
        if (!Enum.IsDefined(source))
        {
            throw new ArgumentOutOfRangeException(
                nameof(source),
                source,
                "The value is not one of the values of NavigationReconciliationSource.");
        }

        if (reason is not null && string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException(
                "The reason is empty or only white space. Pass null for a reconciliation with no reason.",
                nameof(reason));
        }

        BaseState = baseState;
        TargetState = targetState;
        Source = source;
        Reason = reason;
    }

    /// <summary>
    /// Gets the state the change is reported from, which is the target state of the last plan the presenter carried
    /// out, the same state that was given.
    /// </summary>
    public NavigationState BaseState { get; }

    /// <summary>
    /// Gets the state the navigation surface now shows, the same state that was given.
    /// </summary>
    public NavigationState TargetState { get; }

    /// <summary>
    /// Gets what the user did.
    /// </summary>
    public NavigationReconciliationSource Source { get; }

    /// <summary>
    /// Gets the short text for diagnostics that says what happened, exactly as it was given, or
    /// <see langword="null"/> when there is none.
    /// </summary>
    public string? Reason { get; }
}
