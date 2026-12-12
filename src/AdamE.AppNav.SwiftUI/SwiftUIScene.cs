using AdamE.AppNav.Leases;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Presenters;
using AdamE.AppNav.State;
using Foundation;
using UIKit;

namespace AdamE.AppNav.SwiftUI;

/// <summary>One presenter and lease-backed model store survive scene replacement.</summary>
internal sealed class SwiftUIHost<TModel> where TModel : class
{
    private readonly ScreenModels<TModel> _models;
    private readonly Func<RouteEntry, TModel, UIViewController> _mount;
    private readonly NavigationSurfacePresenter _presenter;
    private readonly SemaphoreSlim _handoff = new(1, 1);
    private SwiftUIScene? _current;

    public SwiftUIHost(NavigationTopology topology, NavigationTopologySupport support,
        Func<RouteEntryLease, TModel> create, Func<RouteEntry, TModel, UIViewController> mount)
    {
        _models = new(create);
        _mount = mount;
        _presenter = new(topology, support, DispatchAsync);
    }

    public INavigationPresenter Presenter => _presenter;

    public async Task<SwiftUIScene> AttachAsync(UIWindow window)
    {
        if (!NSThread.IsMain || SynchronizationContext.Current is null)
            throw new InvalidOperationException("Attach from the UI thread.");
        if (window.WindowScene is null)
            throw new InvalidOperationException("The host window must belong to a scene.");

        _presenter.ThrowIfNested();
        await _handoff.WaitAsync();
        try
        {
            if (window.RootViewController is { } existing &&
                (_current?.Window != window || _current.Root != existing))
                throw new InvalidOperationException("The host window already has a root controller.");

            if (_current is not null)
                await _current.DisposeAsync();
            if (window.RootViewController is not null)
                throw new InvalidOperationException("The host window already has a root controller.");

            var renderer = new SwiftUIRenderer<TModel>(_mount, window);
            var surface = new ScreenSurface<TModel, UIViewController>(_models, renderer);
            var scene = new SwiftUIScene(window, renderer.Native.Controller, _presenter.ThrowIfNested,
                renderer.CloseAsync, surface,
                closed =>
                {
                    if (_current == closed)
                        _current = null;
                });
            try
            {
                window.RootViewController = renderer.Native.Controller;
                renderer.Attachment = await _presenter.AttachAsync(surface);
                _current = scene;
                return scene;
            }
            catch
            {
                await scene.DisposeAsync();
                throw;
            }
        }
        finally
        {
            _handoff.Release();
        }
    }

    internal static ValueTask DispatchAsync(Func<ValueTask> callback)
    {
        if (NSThread.IsMain)
            return callback();

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await callback();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        });
        return new(completion.Task);
    }
}

internal sealed class SwiftUIScene(UIWindow window, UIViewController root, Action throwIfNested,
    Func<Task> close, IDisposable surface, Action<SwiftUIScene> released) : IAsyncDisposable
{
    private Task? _closing;
    public UIWindow Window => window;
    internal UIViewController Root => root;

    public ValueTask DisposeAsync()
    {
        if (!NSThread.IsMain)
            throw new InvalidOperationException("Disconnect from the UI thread.");
        if (_closing is { IsCompletedSuccessfully: true })
            return ValueTask.CompletedTask;

        // A factory can start async work that inherits the active presentation callback.
        // Reject it before interrupting the render or joining a close that waits for this turn.
        throwIfNested();
        if (_closing is null || _closing.IsCompleted)
            _closing = DisconnectAsync();
        return new(_closing);
    }

    private async Task DisconnectAsync()
    {
        await close();
        surface.Dispose();
        released(this);
    }
}
