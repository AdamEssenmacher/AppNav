using AdamE.AppNav.Planning;

namespace AdamE.AppNav.Presentation;

/// <summary>
/// Shows navigation state on the navigation surface of a host: the part of the native UI that the presenter alone
/// drives.
/// </summary>
/// <remarks>
/// <para>
/// A presenter is written for one UI technology. The code that carries out an operation, which is a router, gives
/// the presenter the plan of the operation, and takes the operation as carried out only once the task of
/// <see cref="ApplyAsync"/> has completed successfully. What this contract says a router does is what a presenter
/// can rely on from a router; other code that calls a presenter, such as a test, keeps the same rules.
/// </para>
/// <para>
/// <b>Carrying out a plan.</b> What a presenter does for a plan follows from its
/// <see cref="NavigationPlan.Kind"/>. A plan holds a state, not the steps to reach it. For
/// <see cref="NavigationPlanKind.Navigate"/> and <see cref="NavigationPlanKind.Back"/> the presenter changes the
/// surface until it shows the target state, the whole of it; it works out what has to change from what the surface
/// shows and the target state, which can be the state the surface shows already, where there is nothing to change.
/// For <see cref="NavigationPlanKind.Refresh"/> the target state equals the current state of the context, and the
/// presenter shows it anew, all of it, also what the surface seems to show already: the host can have recreated
/// what it shows, so that what the presenter holds for an entry is no longer on the surface. For
/// <see cref="NavigationPlanKind.Reconcile"/> the surface already shows the target state, since the user changed the
/// surface directly: the presenter makes sure that it does, and takes the target state as what it shows, without
/// changing the surface. Where the surface does not show the target state of a reconciliation, the presenter throws,
/// and does not change the surface to make it so. The task of <see cref="ApplyAsync"/> completes successfully only
/// once the surface shows the whole target state.
/// </para>
/// <para>
/// <b>Failing.</b> A presenter that cannot carry out a plan throws; its task does not complete successfully with
/// the surface showing something else. Before it throws it puts the surface back to what it showed when it was
/// called, as far as it had changed it; for a reconciliation it has changed nothing, and leaves the surface as the
/// user left it. A presenter that can show only some shapes of state refuses a plan of another shape before it
/// changes anything, by throwing <see cref="NotSupportedException"/>. An exception a presenter throws fails the
/// operation, whatever its type, and the committed state does not change. It makes no difference whether the
/// exception is thrown by the call or carried by the task it returns, which is awaited once.
/// </para>
/// <para>
/// <b>Cancelling.</b> The token is cancelled when the operation is. A presenter that stops because of the token puts
/// the surface back as for any failure, and then throws <see cref="OperationCanceledException"/> or returns a task
/// that is cancelled. A presenter need not look at the token. Whether it does or not, the same holds: where its
/// task completes successfully, the surface shows the target state, and where it throws, the surface shows what it
/// showed when the presenter was called. A router goes by the task and not by the token: the cutoff for a
/// cancellation is the task completing successfully. Until then a presenter can still stop because of the token,
/// also where the surface already shows the target state while it waits for something more. Once the task has
/// completed successfully, the router commits the target state, also where the token was cancelled in the meantime,
/// so that at that commit the state that is committed is the state the surface shows.
/// </para>
/// <para>
/// <b>What a presenter must not do.</b> A presenter changes the navigation surface only while it carries out a
/// plan; what the user changes on the surface directly is the user's, not the presenter's. It does not take what it
/// shows for the committed state: that state is the router's, and is given with each plan. It always shows the
/// target state of the plan it is given, for a refresh as for any other plan, and never a state it kept from an
/// earlier plan, which can be one that was never committed. It does not share its navigation surface with another
/// router.
/// </para>
/// <para>
/// <b>Calls.</b> A router gives its presenter one plan at a time, and does not give it the next until the task of
/// the last is complete, however it ended. The call can come from any thread: a presenter whose native artifacts
/// belong to one thread takes the work there itself. A presenter must not start another operation on the router
/// that called it and wait for it: operations run one at a time, so the two would wait for each other forever.
/// </para>
/// </remarks>
public interface INavigationPresenter
{
    /// <summary>
    /// Carries out a plan on the navigation surface, so that the surface shows the target state of the plan.
    /// </summary>
    /// <param name="plan">The plan to carry out. A router never gives a <see langword="null"/> one.</param>
    /// <param name="context">
    /// What the presenter is given with the plan: the committed state and the id of the operation. A router never
    /// gives a <see langword="null"/> one.
    /// </param>
    /// <param name="cancellationToken">A token that is cancelled when the operation is.</param>
    /// <returns>
    /// A task that completes successfully once the navigation surface shows the whole target state, and not before.
    /// </returns>
    ValueTask ApplyAsync(
        NavigationPlan plan,
        NavigationPresentationContext context,
        CancellationToken cancellationToken = default);
}
