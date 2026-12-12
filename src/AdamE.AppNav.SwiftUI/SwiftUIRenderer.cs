using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Presenters;
using AdamE.AppNav.State;
using UIKit;

namespace AdamE.AppNav.SwiftUI;

internal sealed class SwiftUIRenderer<TModel>(Func<RouteEntry, TModel, UIViewController> mount, UIWindow window)
    : IScreenRenderer<TModel, UIViewController> where TModel : class
{
    internal NativeScene Native { get; } = new();
    internal NavigationSurfaceAttachment? Attachment { get; set; }
    private TaskCompletionSource? _pending;
    private long _revision;
    private bool _closing;
    private NavigationSurfaceFrame? _frame;
    private Dictionary<nint, string> _ids = [];

    // The native path may be a prefix after a gesture. Resolve identities against this
    // frame's controller handles, including when an entry id survived a replacement.
    private sealed record Layout(NavigationSurfaceFrame? Frame, UIViewController[] Stack,
        UIViewController? Sheet, Dictionary<nint, string> Ids);

    public NavigationSurfaceSnapshot? Read()
    {
        if (_closing || !Native.Settled || Native.Controller.ViewIfLoaded?.Window != window)
            throw new InvalidOperationException("The scene is not showing a settled frame.");
        if (_frame is null)
        {
            if (Native.Stack.Length != 0 || Native.Sheet is not null)
                throw new InvalidOperationException("The initial scene is not empty.");
            return null;
        }

        string Identify(UIViewController controller) => _ids[controller.Handle];
        return new(_frame, Native.Stack.Select(Identify),
            Native.Sheet is { } sheet ? Identify(sheet) : null);
    }

    public UIViewController Mount(RouteEntry entry, TModel model)
    {
        var controller = mount(entry, model);
        if (controller is null || controller.Handle == IntPtr.Zero || controller.ParentViewController is not null ||
            controller.ViewIfLoaded?.Window is not null || Native.Stack.Contains(controller) || Native.Sheet == controller)
            throw new InvalidOperationException("The screen factory must return a new, unmounted controller.");
        return controller;
    }

    public INavigationSurfaceTransaction Prepare(NavigationSurfaceFrame frame, NavigationPlan plan,
        NavigationTopologyMatch? target, IReadOnlyDictionary<string, UIViewController> screens)
    {
        var before = new Layout(_frame, Native.Stack, Native.Sheet, _ids);
        var next = new Layout(frame,
            target is null ? [] : [.. target.Stack.Entries.Select(entry => screens[entry.Id])],
            target?.Modal is { } modal ? screens[modal.RouteEntry.Id] : null,
            screens.ToDictionary(pair => (nint)pair.Value.Handle, pair => pair.Key));
        return new Transaction(this, before, next);
    }

    private sealed class Transaction(SwiftUIRenderer<TModel> renderer, Layout before, Layout next)
        : INavigationSurfaceTransaction
    {
        public async ValueTask ApplyAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Let the transition settle before rollback, even when cancelled during a push.
            await renderer.ShowAsync(next);
            cancellationToken.ThrowIfCancellationRequested();
        }

        public ValueTask RollbackAsync() => renderer.ShowAsync(before);
        public void CompleteRollback() => renderer.Native.Commit();
        public void Commit() => renderer.Native.Commit();
    }

    private async ValueTask ShowAsync(Layout layout)
    {
        ObjectDisposedException.ThrowIf(_closing, this);
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = pending;
        try
        {
            Native.Show(layout.Stack, layout.Sheet, ++_revision, Observed);
            await pending.Task.WaitAsync(TimeSpan.FromSeconds(10));
            _frame = layout.Frame;
            _ids = layout.Ids;
        }
        finally
        {
            _pending = null;
        }
    }

    private void Observed(long revision, bool userChange)
    {
        if (_closing || revision != _revision)
            return;
        if (!userChange)
            _pending?.TrySetResult();
        else if (Attachment is { } attachment && _frame is { } frame)
            _ = ReportAsync(attachment, frame);
    }

    private static async Task ReportAsync(NavigationSurfaceAttachment attachment, NavigationSurfaceFrame frame)
    {
        try
        {
            await attachment.ReportChangeAsync(frame);
        }
        catch (Exception error)
        {
            // An observer can throw. Never unwind a managed exception through a Swift callback.
            System.Diagnostics.Trace.TraceError("SwiftUI observation failed ({0}).", error.GetType().Name);
        }
    }

    internal async Task CloseAsync()
    {
        _closing = true;
        _pending?.TrySetException(new ObjectDisposedException(nameof(SwiftUIScene)));
        if (Attachment is not null)
            await Attachment.DisposeAsync();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Native.Disconnect(stopped.SetResult);
        await stopped.Task;
        var root = Native.Controller;
        if (window.RootViewController == root)
            window.RootViewController = null;
        root.Dispose();
        Native.Dispose();
    }
}
