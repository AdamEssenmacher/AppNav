using AdamE.AppNav.Leases;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Presenters;

/// <summary>
/// Stages the mounts of one native host. After detaching and stopping native use, dispose this surface on
/// the UI thread before awaiting router shutdown. A replacement host shares the models, never the mounts.
/// </summary>
internal sealed class ScreenSurface<TModel, TScreen> : INavigationSurface, IDisposable
    where TModel : class
    where TScreen : class, IDisposable
{
    private readonly ScreenModels<TModel> _models;
    private readonly IScreenRenderer<TModel, TScreen> _renderer;
    private Dictionary<string, Mount> _current = new(StringComparer.Ordinal);
    private readonly List<Mount> _staged = [];
    private NavigationSurfaceFrame? _frame;
    private bool _unsettled;
    private bool _disposed;

    public ScreenSurface(ScreenModels<TModel> models, IScreenRenderer<TModel, TScreen> renderer)
    {
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(renderer);
        _models = models;
        _renderer = renderer;
    }

    public NavigationSurfaceSnapshot? Read()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _renderer.Read();
    }

    public INavigationSurfaceTransaction Prepare(
        NavigationSurfaceFrame frame,
        NavigationPlan plan,
        NavigationPresentationContext context,
        NavigationTopologyMatch? target)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // An unverified rollback invalidates the host even when every mount was reused.
        if (_unsettled)
            throw new InvalidOperationException("The previous render has not been torn down.");

        var leases = context.Leases ?? throw new InvalidOperationException("Screen hosting requires a router.");
        var next = new Dictionary<string, Mount>(StringComparer.Ordinal);
        var screens = new Dictionary<string, TScreen>(StringComparer.Ordinal);
        var actual = plan.Kind == NavigationPlanKind.Refresh ? null : Read();

        try
        {
            if (target is not null)
            {
                // A changed ancestor can replace the native container of every destination above it.
                bool samePrefix = true;
                for (int index = 0; index < target.Stack.Entries.Count; index++)
                    samePrefix = Stage(target.Stack.Entries[index], index, samePrefix);
                if (target.Modal is { } modal)
                    Stage(modal.RouteEntry, stackIndex: null, allowReuse: true);
            }

            var native = _renderer.Prepare(frame, plan, target, screens.AsReadOnly())
                ?? throw new InvalidOperationException("The renderer returned no transaction.");
            _unsettled = true;
            return new Transaction(this, frame, next, native);
        }
        catch
        {
            DiscardStaged();
            throw;
        }

        bool Stage(RouteEntry entry, int? stackIndex, bool allowReuse)
        {
            var lease = _models.Prepare(leases, entry.Id);
            // The model can move. A screen may still belong to the previous native container.
            bool visible = actual is not null && actual.Frame == _frame && (stackIndex is int index
                ? index < actual.StackEntryIds.Count && actual.StackEntryIds[index] == entry.Id
                : actual.ModalEntryId == entry.Id);
            bool reused = true;
            if (!allowReuse || !visible || !_current.TryGetValue(entry.Id, out var mount) ||
                mount.Lease != lease || mount.StackIndex != stackIndex)
            {
                reused = false;
                if (!lease.TryAttach(out var attachment))
                    throw new InvalidOperationException("The screen lease has retired.");

                try
                {
                    var screen = _renderer.Mount(entry, _models.Get(lease))
                        ?? throw new InvalidOperationException("The renderer returned no screen.");
                    mount = new Mount(lease, attachment, screen, stackIndex);
                    _staged.Add(mount);
                }
                catch
                {
                    attachment.Dispose();
                    throw;
                }
            }

            next.Add(entry.Id, mount);
            screens.Add(entry.Id, mount.Screen);
            return reused;
        }
    }

    public void AcceptReconciliation(NavigationTopologyMatch? target)
    {
        // Verification only permits a stack prefix and optional modal dismissal.
        Dictionary<string, Mount> kept = new(StringComparer.Ordinal);
        if (target is not null)
        {
            foreach (var entry in target.Stack.Entries)
                kept.Add(entry.Id, _current[entry.Id]);
            if (target.Modal is { } modal)
                kept.Add(modal.RouteEntry.Id, _current[modal.RouteEntry.Id]);
        }
        Adopt(kept);
    }

    private void Adopt(Dictionary<string, Mount> next)
    {
        var previous = _current;
        _current = next;
        _staged.Clear();
        foreach (var (id, mount) in previous.Reverse())
        {
            if (!next.TryGetValue(id, out var retained) || retained != mount)
                mount.Dispose();
        }
    }

    private void DiscardStaged()
    {
        for (int index = _staged.Count - 1; index >= 0; index--)
            _staged[index].Dispose();
        _staged.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        DiscardStaged();
        Adopt(new(StringComparer.Ordinal));
    }

    private sealed class Mount(RouteEntryLease lease, IDisposable attachment, TScreen screen, int? stackIndex) : IDisposable
    {
        public RouteEntryLease Lease { get; } = lease;
        public TScreen Screen { get; } = screen;
        public int? StackIndex { get; } = stackIndex;

        public void Dispose()
        {
            try
            {
                Screen.Dispose();
            }
            catch (Exception failure)
            {
                // The render has already settled. Report teardown failure through Released and router disposal
                // without changing that outcome or skipping the remaining mounts.
                Lease.Own(() => ValueTask.FromException(failure));
            }
            finally
            {
                attachment.Dispose();
            }
        }
    }

    private sealed class Transaction(
        ScreenSurface<TModel, TScreen> surface,
        NavigationSurfaceFrame frame,
        Dictionary<string, Mount> next,
        INavigationSurfaceTransaction native) : INavigationSurfaceTransaction
    {
        public ValueTask ApplyAsync(CancellationToken cancellationToken) => native.ApplyAsync(cancellationToken);

        public ValueTask RollbackAsync() => native.RollbackAsync();

        public void CompleteRollback()
        {
            // Only verification of the restored frame lets us release the staged screens.
            native.CompleteRollback();
            surface.DiscardStaged();
            surface._unsettled = false;
        }

        public void Commit()
        {
            native.Commit();
            surface._frame = frame;
            surface.Adopt(next);
            surface._unsettled = false;
        }
    }
}
