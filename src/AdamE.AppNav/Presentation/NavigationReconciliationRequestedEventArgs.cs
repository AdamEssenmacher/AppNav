namespace AdamE.AppNav.Presentation;

/// <summary>
/// What a presenter gives with <see cref="INavigationPresenter.ReconciliationRequested"/>: the reconciliation it
/// reports.
/// </summary>
public sealed class NavigationReconciliationRequestedEventArgs : EventArgs
{
    private readonly TaskCompletionSource _handlersCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private NavigationReconciliationRequestedEventArgs(NavigationReconciliation reconciliation)
    {
        Reconciliation = reconciliation;
    }

    internal Task HandlersCompleted => _handlersCompleted.Task;

    /// <summary>
    /// Raises <see cref="INavigationPresenter.ReconciliationRequested"/> with fresh arguments for this report.
    /// </summary>
    /// <param name="sender">The presenter reporting the change.</param>
    /// <param name="handler">The presenter's event delegate, or <see langword="null"/> if nobody listens.</param>
    /// <param name="reconciliation">The reconciliation to report.</param>
    /// <remarks>
    /// Pass the whole delegate in one call. Handlers run synchronously in order. If one throws, its exception
    /// propagates and later handlers do not run. A router that received the report can begin reconciling only
    /// once the synchronous invocation has ended, even if a handler threw. A handler must not synchronously
    /// wait for work on that router. Work after an asynchronous handler yields is outside this guarantee.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sender"/> or <paramref name="reconciliation"/> is <see langword="null"/>, even if nobody listens.
    /// </exception>
    public static void Raise(
        INavigationPresenter sender,
        EventHandler<NavigationReconciliationRequestedEventArgs>? handler,
        NavigationReconciliation reconciliation)
    {
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(reconciliation);
        if (handler is null)
            return;

        var arguments = new NavigationReconciliationRequestedEventArgs(reconciliation);
        try
        {
            handler(sender, arguments);
        }
        finally
        {
            arguments._handlersCompleted.SetResult();
        }
    }

    /// <summary>
    /// Gets the reconciliation that is reported, the same one that was given.
    /// </summary>
    public NavigationReconciliation Reconciliation { get; }
}
