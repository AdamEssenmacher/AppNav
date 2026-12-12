using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Tests.Presentation;

internal sealed class ReportingPresenter : INavigationPresenter
{
    public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested;

    public void Report()
    {
        var reconciliation = new NavigationReconciliation(
            NavigationState.Empty, NavigationState.Empty, NavigationReconciliationSource.HostBack);
        NavigationReconciliationRequestedEventArgs.Raise(this, ReconciliationRequested, reconciliation);
    }

    public ValueTask ApplyAsync(
        NavigationPlan plan,
        NavigationPresentationContext context,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
