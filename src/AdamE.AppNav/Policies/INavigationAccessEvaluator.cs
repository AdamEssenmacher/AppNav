namespace AdamE.AppNav.Policies;

/// <summary>
/// Decides, for the <see cref="AccessGateNavigationPolicy"/>, whether a navigation request is allowed: whether it
/// goes on as it is, or the navigation is sent to another route instead, with the request kept for later or not.
/// </summary>
/// <remarks>
/// <para>
/// An evaluator is the app's part of the access gate. It says who may go where, as an evaluator that sends every
/// request to the sign-in screen while no user is signed in does, and the gate does the rest: it makes the request
/// the navigation goes on with, and has the request that was asked kept where the evaluator says so.
/// </para>
/// <para>
/// <b>When an evaluator is called.</b> The gate calls it once each time the gate is given a request, with the context
/// the gate was given and the token of the navigation. The gate is a request policy, so that is once the request has
/// been resolved to a route, and again for the request a redirect led to, the gate's own redirect included, when the
/// navigation gets as far as the gate again. An evaluator reads where the request goes from the
/// <see cref="NavigationRequestPolicyContext.Route"/> and <see cref="NavigationRequestPolicyContext.Metadata"/> of the
/// context, not from the request, whose route is <see langword="null"/> when it was made for a URI.
/// </para>
/// <para>
/// <b>What an evaluator returns.</b> It returns a decision, which is not <see langword="null"/>:
/// <see cref="NavigationAccessDecision.Allow"/>, <see cref="NavigationAccessDecision.Redirect"/> or
/// <see cref="NavigationAccessDecision.DeferAndRedirect"/>. An evaluator that returns <see langword="null"/> fails
/// the navigation: the gate throws <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// <b>Being asked about where it sent a request.</b> A redirect runs the transformers and the policies again, so when
/// the navigation gets as far as the gate again, the evaluator is asked about the request the gate is then given. The
/// simple pattern is to allow it: where nothing before the gate changes the copy, that is the request for the route the
/// evaluator sent the navigation to, such as the sign-in screen. An evaluator can also send that request on, as from
/// the sign-in screen to a screen that chooses how to sign in, and allow the request for that one. It sends it on with
/// <see cref="NavigationAccessDecision.Redirect"/>: with <see cref="NavigationAccessDecision.DeferAndRedirect"/> the
/// gate would hand the store the request for the sign-in screen, to be replayed later. Its redirects are held by the
/// rules for every policy: each counts toward the bound on redirects, a redirect beyond the bound fails the navigation,
/// and so does a redirect to a target the navigation has had before, which is a loop. The gate has a rule of its own: a
/// decision that redirects to a route that equals the one the request already resolved to is a mistake of the
/// evaluator, and fails the navigation: the gate throws <see cref="InvalidOperationException"/>, and that call of the
/// gate keeps no request. A request the gate kept when it sent the navigation there stays in the store. Where a
/// transformer or a policy before the gate sends the copy on to another route, and the navigation gets as far as the
/// gate, the evaluator is asked about that route: an evaluator that allows only the sign-in screen, behind a policy
/// that sends the sign-in screen on to an onboarding screen, sends the navigation back to the sign-in screen, which is
/// a loop.
/// </para>
/// <para>
/// <b>Refusing.</b> An evaluator refuses a request by throwing. The gate does not catch the exception, so it fails the
/// navigation as one from any policy does, and that call of the gate keeps no request. A request that an earlier call
/// of the gate kept in the same navigation stays in the store: an evaluator that defers a link and then throws when it
/// is asked about the route it sent to leaves the link kept. It makes no difference whether the exception is thrown by
/// the call or carried by the task it returns, which is awaited once.
/// </para>
/// <para>
/// <b>What else an evaluator does.</b> An evaluator is part of a policy, and what a request policy must keep to
/// holds for it: whatever it does besides deciding is done whether or not the navigation then succeeds, and can be
/// done more than once in one navigation.
/// </para>
/// <para>
/// <b>Cancelling.</b> The token is cancelled when the navigation is. An evaluator that waits for anything passes it
/// on. One that stops because of the token throws <see cref="OperationCanceledException"/>, or returns a task that
/// is cancelled, which ends the navigation as any exception from a policy does. An evaluator need not look at the
/// token.
/// </para>
/// <para>
/// <b>Threads.</b> The call can come from any thread. An evaluator of a gate that several routers share can be
/// called by them at once. An evaluator must not start another operation on the router that called it and wait for
/// it: operations run one at a time, so the two would wait for each other forever.
/// </para>
/// </remarks>
public interface INavigationAccessEvaluator
{
    /// <summary>
    /// Returns what becomes of a request, by the rules the remarks of this interface give.
    /// </summary>
    /// <param name="context">
    /// What the access gate was given: the request as it now is, the route it resolved to with its metadata, the
    /// state the app is in and the id of the operation. It is never <see langword="null"/>.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the navigation.</param>
    /// <returns>The decision, which is not <see langword="null"/>.</returns>
    ValueTask<NavigationAccessDecision> EvaluateAsync(
        NavigationRequestPolicyContext context,
        CancellationToken cancellationToken = default);
}
