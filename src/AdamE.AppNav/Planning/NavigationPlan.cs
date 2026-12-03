using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

/// <summary>
/// What an operation is to lead to: the whole navigation state the app is to be in once the operation has been
/// carried out, with what kind of operation it is for and how the state was arrived at.
/// </summary>
/// <remarks>
/// <para>
/// A plan holds the complete target state, not the steps to reach it. The code that shows the state, which is a
/// <see cref="Presentation.INavigationPresenter"/>, works out what has to change from what its navigation surface
/// shows. Because a <see cref="NavigationState"/> that breaks a rule cannot be made, a plan always holds a valid
/// state, and nothing checks the rules of that state again. Code that is given a plan can still refuse it for
/// reasons of its own, as code that can show only some shapes of state does.
/// </para>
/// <para>
/// A plan can lead to the state the app is already in, when there is nothing to change: it is still a plan, and its
/// target state then equals the current one.
/// </para>
/// <para>
/// A plan is immutable, and safe to share across threads as far as its target state is. Two plans are equal when
/// their target states are equal, they are of the same kind, both or neither is a contextual fallback, and their
/// reasons are equal, compared ordinally and case-sensitively, or both have none; <c>==</c> and <c>!=</c> agree with
/// <see cref="Equals(NavigationPlan)"/>. A plan's <see cref="object.ToString"/> prints nothing it holds, and the
/// exceptions its constructors raise contain neither the reason nor any part of the state; the one for a kind that
/// is not a kind gives the number that was passed. Comparing and hashing a plan compares and hashes its
/// target state, which calls the <see cref="object.Equals(object)"/> and <see cref="object.GetHashCode"/> of the
/// app's routes and metadata values: an exception one of them throws is not the plan's, and propagates unchanged.
/// </para>
/// </remarks>
public sealed class NavigationPlan : IEquatable<NavigationPlan>
{
    /// <summary>
    /// Initializes a plan for a navigation that leads to a state: its kind is
    /// <see cref="NavigationPlanKind.Navigate"/>, it is not a contextual fallback, and it has no reason.
    /// </summary>
    /// <param name="targetState">The state the app is to be in once the navigation has been carried out.</param>
    /// <exception cref="ArgumentNullException"><paramref name="targetState"/> is <see langword="null"/>.</exception>
    public NavigationPlan(NavigationState targetState)
        : this(targetState, NavigationPlanKind.Navigate, false, null)
    {
    }

    /// <summary>
    /// Initializes a plan with every part given.
    /// </summary>
    /// <param name="targetState">The state the app is to be in once the operation has been carried out.</param>
    /// <param name="kind">The kind of operation the plan is for.</param>
    /// <param name="contextualFallback">
    /// Whether the request asked for its destination to be added to where the app is, or put in place of what is on
    /// top, and that could not be done, so that the plan shows the destination in the shape declared for its route
    /// instead. A request that left the choice to the planner counts as asking for what the planner took it as. Only
    /// a plan of the kind <see cref="NavigationPlanKind.Navigate"/> can be one.
    /// </param>
    /// <param name="reason">
    /// A short text for diagnostics that says how the plan was arrived at, such as <c>Dismiss modal</c>, or
    /// <see langword="null"/> for none; otherwise not empty and not only white space. It is kept exactly as given,
    /// with any leading or trailing white space. Use fixed words: diagnostics may write a reason as it is, so it must
    /// not contain a value of a route, of metadata or of a link.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="targetState"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a value of <see cref="NavigationPlanKind"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="contextualFallback"/> is <see langword="true"/> and <paramref name="kind"/> is not
    /// <see cref="NavigationPlanKind.Navigate"/>; or <paramref name="reason"/> is empty or only white space. The
    /// arguments are checked in order, and no message contains the reason or any part of the state.
    /// </exception>
    public NavigationPlan(
        NavigationState targetState,
        NavigationPlanKind kind,
        bool contextualFallback,
        string? reason)
    {
        ArgumentNullException.ThrowIfNull(targetState);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "The value is not one of the values of NavigationPlanKind.");
        }

        if (contextualFallback && kind != NavigationPlanKind.Navigate)
        {
            throw new ArgumentException(
                "Only a plan of the kind Navigate can be a contextual fallback: a fallback is what a planner makes " +
                "when a navigation request's disposition could not be carried out as asked, and no request is " +
                "planned for a Back, a reconciliation or a refresh.",
                nameof(contextualFallback));
        }

        if (reason is not null && string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException(
                "The reason is empty or only white space. Pass null for a plan with no reason.",
                nameof(reason));
        }

        TargetState = targetState;
        Kind = kind;
        ContextualFallback = contextualFallback;
        Reason = reason;
    }

    /// <summary>
    /// Gets the state the app is to be in once the operation has been carried out.
    /// </summary>
    public NavigationState TargetState { get; }

    /// <summary>
    /// Gets the kind of operation the plan is for.
    /// </summary>
    public NavigationPlanKind Kind { get; }

    /// <summary>
    /// Gets whether the plan shows its destination in the shape declared for its route because the request asked
    /// for it to be added to where the app is, or put in place of what is on top, and that could not be done. Such
    /// a plan gives up the stacks and selections the request meant to keep. A plan for a request that asked for the
    /// declared shape is not a fallback, and a request that left the choice to the planner counts as asking for what
    /// the planner took it as. It is <see langword="true"/> only for a plan of the kind
    /// <see cref="NavigationPlanKind.Navigate"/>.
    /// </summary>
    public bool ContextualFallback { get; }

    /// <summary>
    /// Gets the short text for diagnostics that says how the plan was arrived at, exactly as it was given, or
    /// <see langword="null"/> when it has none.
    /// </summary>
    public string? Reason { get; }

    /// <summary>
    /// Determines whether this plan equals another: whether their target states are equal, they are of the same
    /// kind, both or neither is a contextual fallback, and their reasons are equal or both have none.
    /// </summary>
    /// <param name="other">The plan to compare with.</param>
    /// <returns><see langword="true"/> when the plans are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(NavigationPlan? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return Kind == other.Kind
            && ContextualFallback == other.ContextualFallback
            && string.Equals(Reason, other.Reason, StringComparison.Ordinal)
            && TargetState.Equals(other.TargetState);
    }

    /// <summary>
    /// Determines whether this plan equals an object: whether it is a plan with every part equal.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal plan; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as NavigationPlan);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(NavigationPlan)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TargetState);
        hash.Add(Kind);
        hash.Add(ContextualFallback);
        hash.Add(Reason, StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two plans are equal, as <see cref="Equals(NavigationPlan)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(NavigationPlan? left, NavigationPlan? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two plans are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(NavigationPlan? left, NavigationPlan? right)
    {
        return !(left == right);
    }
}
