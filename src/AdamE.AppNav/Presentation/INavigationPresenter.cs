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
/// plan; what the user changes on the surface directly is the user's, not the presenter's, and the presenter reports
/// it by raising <see cref="ReconciliationRequested"/>. It does not take what it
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
    /// Occurs when the user has changed the navigation surface directly.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A presenter raises the event once the surface shows the user's change, with a
    /// <see cref="NavigationReconciliation"/> that names the state the change is reported from, which is the target
    /// state of the last plan the presenter carried out, and the whole state the surface now shows. It raises it for
    /// a change of the user only, never for what it changed itself while it carried out a plan. It raises its
    /// reports one at a time, in the order of the changes, from whichever thread it works on. The sender is the
    /// presenter, and the arguments are never <see langword="null"/>. The presenter must call
    /// <see cref="NavigationReconciliationRequestedEventArgs.Raise"/> once with the whole event delegate.
    /// </para>
    /// <para>
    /// A presenter raises no report while it carries out a plan. In that time the surface is the presenter's: it
    /// keeps what the user does from taking effect on the surface until the plan is done, as a host that takes no
    /// input during a transition does. Where it cannot, and a change of the user takes effect while a plan is
    /// carried out, the surface can no longer be taken to show the target state. The plan then fails as for any
    /// other reason: the presenter puts the surface back to what it showed when it was called, which undoes the
    /// user's change as well, and throws.
    /// </para>
    /// <para>
    /// A router listens to the event of its presenter. Its handler queues the reconciliation and returns without
    /// throwing for one that it cannot carry out. The router waits until the synchronous invocation of the event
    /// has ended before carrying out that report, even on another thread. Handlers must not synchronously wait
    /// for work on the router, since the report can already hold the next turn. A router that takes a
    /// reconciliation gives it back to the presenter as a plan of the kind
    /// <see cref="Planning.NavigationPlanKind.Reconcile"/>, whose target state is the one that was reported, with a
    /// context that has the reconciliation itself, the same one. A presenter is not told of a reconciliation that a
    /// router does not take. A router gives the reconciliations of its presenter back in the order in which they
    /// were raised, and gives none back that was raised before one it has already given back: once the plan of a
    /// report has come, the plan of an earlier report does not come any more.
    /// </para>
    /// <para>
    /// A later report makes an earlier one out of date. Where the user changes the surface again before the plan of
    /// an earlier report has come, the presenter reports again, from the same state, with the whole state the
    /// surface now shows. Where a presenter has raised reports since the last plan it carried out, it takes a plan
    /// of the kind <see cref="Planning.NavigationPlanKind.Reconcile"/> only for the last of them: one whose context
    /// has that reconciliation, the same one, as its <see cref="NavigationPresentationContext.Reconciliation"/>. It
    /// refuses the plan of an earlier report by throwing, also where the surface shows the target state of that
    /// report again, as after the user has gone somewhere, come back and gone there once more. It tells the two
    /// by the reconciliation and not by the target state, since two reports can have the same target state.
    /// </para>
    /// <para>
    /// A presenter that has not carried out a plan has no state to report from, and reports nothing. So does one
    /// with nobody listening: the surface goes on showing what the user made it show, and the next report gives the
    /// whole state the surface shows then.
    /// </para>
    /// </remarks>
    event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested;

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
