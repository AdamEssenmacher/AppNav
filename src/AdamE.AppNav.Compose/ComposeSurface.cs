using AdamE.AppNav.Presenters;
using Android.Views;
using AndroidX.Activity;
using Dev.Adame.Appnav;

namespace AdamE.AppNav.Compose;

// One instance per activity. The caller owns the views until it has verified the render
// or restoration, or has stopped native use by disposing the surface on the UI thread.
internal sealed class ComposeSurface<TFrame> : IDisposable where TFrame : class
{
    private readonly ComposeBridge _bridge;
    private readonly SurfaceEvents _events;
    private readonly Action<Observation> _back;
    private long _revision;
    private TaskCompletionSource? _pending;
    private Content? _rendering;
    private Content? _committed;
    private Content? _staged;
    private bool _closed;
    private bool _disposed;

    internal sealed record Observation(TFrame Frame, string[] Stack, string? ModalId);
    internal sealed record Content(TFrame Frame, string[] Stack, View[] Views, string? ModalId, View? Modal);

    public ComposeSurface(ComponentActivity activity, Action<Observation> back)
    {
        _back = back;
        _events = new SurfaceEvents(Rendered, Back, Closed);
        _bridge = new ComposeBridge(activity, _events);
    }

    public Observation? Visible { get; private set; }

    public Transaction Prepare(TFrame frame, string[] ids, string? modalId, IReadOnlyDictionary<string, View> screens)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (_staged is not null)
            throw new InvalidOperationException("The previous render has not settled.");

        _staged = new Content(frame, ids, [.. ids.Select(id => screens[id])], modalId,
            modalId is null ? null : screens[modalId]);
        return new Transaction(this);
    }

    private async ValueTask RenderAsync(Content? content, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        token.ThrowIfCancellationRequested();
        _rendering = content;
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = pending;
        try
        {
            _bridge.Show(checked(++_revision), content?.Stack ?? [], content?.Views ?? [], content?.ModalId, content?.Modal);
            // A paused activity or an obscured dialog may stay alive without ever drawing.
            await pending.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            ObjectDisposedException.ThrowIf(_closed, this);
        }
        catch (TimeoutException)
        {
            _pending = null;
            _bridge.Close();
            throw;
        }
        finally
        {
            _pending = null;
            _rendering = null;
        }
    }

    private void Rendered(long revision, string[] ids, string? modalId)
    {
        if (_closed || revision != _revision || _pending is not { Task.IsCompleted: false } pending)
            return;

        Visible = _rendering is null ? null : new Observation(_rendering.Frame, ids, modalId);
        pending.SetResult();
    }

    private void Back(long revision)
    {
        if (!_closed && revision == _revision && _staged is null && Visible is { } visible)
            _back(visible);
    }

    private void Closed()
    {
        _closed = true;
        Visible = null;
        _committed = null;
        _staged = null;
        _pending?.TrySetException(new ObjectDisposedException(nameof(ComposeSurface<TFrame>)));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _bridge.Close();
        _bridge.Dispose();
        _events.Dispose();
        _disposed = true;
    }

    internal sealed class Transaction(ComposeSurface<TFrame> surface) : INavigationSurfaceTransaction
    {
        private bool _started;

        public ValueTask ApplyAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            _started = true;
            return surface.RenderAsync(surface._staged, token);
        }

        public ValueTask RollbackAsync() => _started
            ? surface.RenderAsync(surface._committed, CancellationToken.None)
            : ValueTask.CompletedTask;

        public void CompleteRollback() => surface._staged = null;

        public void Commit()
        {
            surface._committed = surface._staged;
            surface._staged = null;
        }
    }
}

// Android creates one Java peer for this callback type. Keep it independent of the frame type.
internal sealed class SurfaceEvents(Action<long, string[], string?> rendered, Action<long> back, Action closed)
    : Java.Lang.Object, ISurfaceEvents
{
    public void Rendered(long revision, string[] ids, string? modalId) => rendered(revision, ids, modalId);
    public void Back(long revision) => back(revision);
    public void Closed() => closed();
}
