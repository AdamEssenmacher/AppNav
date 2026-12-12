namespace AdamE.AppNav.Back;

/// <summary>Decides whether a proposed Back may proceed to presentation.</summary>
/// <remarks>
/// A policy can veto the candidate. It cannot replace it or commit any change. Even after approval another
/// policy may veto the plan or presentation may fail. Calls may come from any thread, even concurrently for a
/// policy shared across routers. Never wait for another operation on the calling router.
/// </remarks>
public interface IBackPolicy
{
    /// <summary>Checks the candidate plan against the state the Back would leave.</summary>
    /// <param name="context">The original planning context and the proposed Back plan.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>
    /// <see langword="true"/> to allow the plan or <see langword="false"/> to cancel the Back. A veto consumes
    /// the Back. Only an unhandled Back leaves the host free to apply its root behavior.
    /// </returns>
    /// <exception cref="OperationCanceledException">The policy stopped because of the token.</exception>
    ValueTask<bool> CanGoBackAsync(BackPolicyContext context, CancellationToken cancellationToken = default);
}
