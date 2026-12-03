namespace AdamE.AppNav.Presentation;

/// <summary>
/// What a presenter gives with <see cref="INavigationPresenter.ReconciliationRequested"/>: the reconciliation it
/// reports.
/// </summary>
public sealed class NavigationReconciliationRequestedEventArgs : EventArgs
{
    /// <summary>
    /// Initializes the arguments of the event with the reconciliation that is reported.
    /// </summary>
    /// <param name="reconciliation">The reconciliation.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reconciliation"/> is <see langword="null"/>.
    /// </exception>
    public NavigationReconciliationRequestedEventArgs(NavigationReconciliation reconciliation)
    {
        ArgumentNullException.ThrowIfNull(reconciliation);
        Reconciliation = reconciliation;
    }

    /// <summary>
    /// Gets the reconciliation that is reported, the same one that was given.
    /// </summary>
    public NavigationReconciliation Reconciliation { get; }
}
