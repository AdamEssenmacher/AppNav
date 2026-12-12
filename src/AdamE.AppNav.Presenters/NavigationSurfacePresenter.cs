using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Presenters;

/// <summary>
/// Applies router plans to one replaceable surface. The presenter serializes attachment, rendering,
/// detachment and user reports. The host owns the surfaces.
/// </summary>
internal sealed class NavigationSurfacePresenter : INavigationPresenter
{
    private readonly NavigationTopology _topology;
    private readonly NavigationTopologySupport _support;
    private readonly SurfaceTurns _turns;
    private INavigationSurface? _surface;
    private NavigationSurfaceAttachment? _attachment;
    private NavigationSurfaceFrame? _frame;
    private NavigationState? _state;
    private NavigationTopologyMatch? _target;
    private NavigationReconciliation? _latest;
    private volatile SurfaceWrite? _write;

    /// <summary>
    /// Creates a presenter for the given topology and stack limit. The dispatcher runs each callback exactly
    /// once on the UI synchronization context and returns its completion, including any exception.
    /// </summary>
    public NavigationSurfacePresenter(
        NavigationTopology topology,
        NavigationTopologySupport support,
        Func<Func<ValueTask>, ValueTask> dispatch)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(support);
        ArgumentNullException.ThrowIfNull(dispatch);
        _topology = topology;
        _support = support;
        _turns = new SurfaceTurns(dispatch);
    }

    /// <inheritdoc/>
    public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested;

    // Native hosts must reject a nested turn before interrupting a render or caching a close task.
    internal void ThrowIfNested() => _turns.ThrowIfNested();

    /// <summary>
    /// Replaces the surface after any active transaction finishes. Call the router's refresh operation to
    /// show the current state. No rendering or reports occur automatically on attachment.
    /// </summary>
    public async ValueTask<NavigationSurfaceAttachment> AttachAsync(INavigationSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var attachment = new NavigationSurfaceAttachment(this);
        await _turns.RunAsync(() =>
        {
            Clear();
            _attachment = attachment;
            _surface = surface;
            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);
        return attachment;
    }

    internal ValueTask DetachAsync(NavigationSurfaceAttachment attachment) => _turns.RunAsync(() =>
    {
        if (_attachment == attachment)
            Clear();
        return ValueTask.CompletedTask;
    });

    private void Clear()
    {
        _surface = null;
        _attachment?.Invalidate();
        _attachment = null;
        _frame = null;
        _state = null;
        _target = null;
        _latest = null;
    }

    /// <inheritdoc/>
    public ValueTask ApplyAsync(
        NavigationPlan plan,
        NavigationPresentationContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(context);
        return _turns.RunAsync(() =>
        {
            var target = _topology.Match(plan.TargetState, _support);
            var surface = _surface ?? throw new InvalidOperationException("No navigation surface is attached.");
            return _turns.OnUiAsync(async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (plan.Kind == NavigationPlanKind.Reconcile)
                    Verify(surface, plan, context, target);
                else
                    await RenderAsync(surface, plan, context, target, cancellationToken);

                _state = plan.TargetState;
                _target = target;
                _latest = null;
            });
        }, cancellationToken);
    }

    private void Verify(
        INavigationSurface surface,
        NavigationPlan plan,
        NavigationPresentationContext context,
        NavigationTopologyMatch? target)
    {
        if (_latest is null || _latest != context.Reconciliation || !ReferenceEquals(_state, _latest.BaseState) ||
            !ReferenceEquals(plan.TargetState, _latest.TargetState) || _frame is null ||
            surface.Read()?.Matches(_frame, target) != true)
        {
            throw new InvalidOperationException("The report is stale or the surface no longer shows its target.");
        }

        surface.AcceptReconciliation(target);
    }

    private async ValueTask RenderAsync(
        INavigationSurface surface,
        NavigationPlan plan,
        NavigationPresentationContext context,
        NavigationTopologyMatch? target,
        CancellationToken token)
    {
        var frame = new NavigationSurfaceFrame();
        var write = new SurfaceWrite(_attachment!, _frame, frame);
        _write = write;
        try
        {
            var before = surface.Read();
            var transaction = surface.Prepare(frame, plan, context, target);
            await write.ExecuteAsync(surface, transaction, before, actual => actual?.Matches(frame, target) == true,
                Clear, token);
            _frame = frame;
        }
        finally
        {
            _write = null;
        }
    }

    internal ValueTask ReportChangeAsync(NavigationSurfaceAttachment attachment, NavigationSurfaceFrame frame)
    {
        // A write owns all callbacks through its last host call, including those from stale frames.
        // None may wait for that same turn, even on a thread with a different execution context.
        if (_write is { } write)
        {
            write.Observe(attachment, frame);
            return ValueTask.CompletedTask;
        }

        return _turns.RunAsync(() =>
        {
            if (_attachment != attachment || _frame != frame || _state is null)
                return ValueTask.CompletedTask;

            return _turns.OnUiAsync(() =>
            {
                _latest = null;
                var actual = _surface!.Read();
                if (actual?.Frame != frame)
                    throw new InvalidOperationException("The observed frame is no longer mounted.");

                var report = actual.Report(_state, _target);
                if (report is not null && ReconciliationRequested is { } handlers)
                {
                    _latest = report;
                    _turns.Notify(() => NavigationReconciliationRequestedEventArgs.Raise(this, handlers, report));
                }
                return ValueTask.CompletedTask;
            });
        });
    }
}
