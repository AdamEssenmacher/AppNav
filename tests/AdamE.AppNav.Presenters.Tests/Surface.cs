using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;

namespace AdamE.AppNav.Presenters.Tests;

internal sealed class Surface : INavigationSurface
{
    public NavigationSurfaceSnapshot? Shown { get; set; }
    public List<NavigationPlanKind> Plans { get; } = [];
    public int Commits { get; private set; }
    public int Rollbacks { get; private set; }
    public int CompletedRollbacks { get; private set; }
    public Action? Reading { get; set; }
    public Action? CompletingRollback { get; set; }
    public Action? CheckAccess { get; set; }
    public Action<NavigationPresentationContext>? Preparing { get; set; }
    public Func<CancellationToken, ValueTask>? Applying { get; set; }
    public bool SkipRestore { get; set; }
    public Func<ValueTask>? Restoring { get; set; }
    public Action? RollingBack { get; set; }
    public Action? Committing { get; set; }

    public List<NavigationTopologyMatch?> Accepted { get; } = [];

    public void AcceptReconciliation(NavigationTopologyMatch? target)
    {
        CheckAccess?.Invoke();
        Accepted.Add(target);
    }

    public NavigationSurfaceSnapshot? Read()
    {
        CheckAccess?.Invoke();
        Reading?.Invoke();
        return Shown;
    }

    public INavigationSurfaceTransaction Prepare(
        NavigationSurfaceFrame frame,
        NavigationPlan plan,
        NavigationPresentationContext context,
        NavigationTopologyMatch? target)
    {
        CheckAccess?.Invoke();
        Plans.Add(plan.Kind);
        Preparing?.Invoke(context);
        return new Transaction(this, Shown, new NavigationSurfaceSnapshot(
            frame, target?.Stack.Entries.Select(entry => entry.Id) ?? [], target?.Modal?.RouteEntry.Id));
    }

    private sealed class Transaction(
        Surface surface,
        NavigationSurfaceSnapshot? before,
        NavigationSurfaceSnapshot target) : INavigationSurfaceTransaction
    {
        public ValueTask ApplyAsync(CancellationToken cancellationToken)
        {
            surface.CheckAccess?.Invoke();
            surface.Shown = target;
            return surface.Applying?.Invoke(cancellationToken) ?? ValueTask.CompletedTask;
        }

        public async ValueTask RollbackAsync()
        {
            surface.CheckAccess?.Invoke();
            surface.Rollbacks++;
            surface.RollingBack?.Invoke();
            if (surface.Restoring is { } restore)
                await restore();
            if (!surface.SkipRestore)
                surface.Shown = before;
        }

        public void CompleteRollback()
        {
            surface.CheckAccess?.Invoke();
            surface.CompletedRollbacks++;
            surface.CompletingRollback?.Invoke();
        }

        public void Commit()
        {
            surface.CheckAccess?.Invoke();
            surface.Commits++;
            surface.Committing?.Invoke();
        }
    }
}
