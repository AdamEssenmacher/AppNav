using AdamE.AppNav.Leases;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Presenters;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using Android.Views;
using AndroidX.Activity;

namespace AdamE.AppNav.Compose;

// Retained with one router. Attach and dispose activity hosts on the main thread.
internal sealed class ComposePresenter<TModel> where TModel : class
{
    private readonly NavigationSurfacePresenter _presenter;
    private readonly ScreenModels<TModel> _models;
    private readonly string _window;
    private Host? _current;

    public ComposePresenter(NavigationTopology topology, NavigationTopologySupport support, Func<RouteEntryLease, TModel> create)
    {
        _presenter = new NavigationSurfacePresenter(topology, support, DispatchAsync);
        _models = new ScreenModels<TModel>(create);
        _window = topology.WindowId;
    }

    public INavigationPresenter Presenter => _presenter;

    public async ValueTask<IAsyncDisposable> AttachAsync(
        ComponentActivity activity,
        IRouterNavigator router,
        Func<RouteEntry, TModel, View> mount,
        Action<Exception> onBackFailure)
    {
        var host = new Host(this, activity, router, mount, onBackFailure);
        try
        {
            await host.AttachAsync();
            _current = host;
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    private static ValueTask DispatchAsync(Func<ValueTask> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Android.App.Application.SynchronizationContext.Post(async _ =>
        {
            try
            {
                await action();
                completion.SetResult();
            }
            catch (Exception failure)
            {
                completion.SetException(failure);
            }
        }, null);
        return new ValueTask(completion.Task);
    }

    private sealed class Host : IAsyncDisposable
    {
        private readonly ComposePresenter<TModel> _owner;
        private readonly IRouterNavigator _router;
        private readonly Action<Exception> _onBackFailure;
        private readonly ComposeRenderer<TModel> _renderer;
        private readonly ScreenSurface<TModel, View> _surface;
        private NavigationSurfaceAttachment? _attachment;
        private NavigationSurfaceFrame? _handlingBack;

        public Host(ComposePresenter<TModel> owner, ComponentActivity activity, IRouterNavigator router,
            Func<RouteEntry, TModel, View> mount, Action<Exception> onBackFailure)
        {
            _owner = owner;
            _router = router;
            _onBackFailure = onBackFailure;
            _renderer = new ComposeRenderer<TModel>(activity, mount, Back);
            _surface = new ScreenSurface<TModel, View>(owner._models, _renderer);
        }

        public async ValueTask AttachAsync() => _attachment = await _owner._presenter.AttachAsync(_surface);

        private void Back(ComposeSurface<NavigationSurfaceFrame>.Observation observed)
        {
            // Delivery of the next frame can precede continuation of the prior Back task.
            if (_owner._current == this && _handlingBack != observed.Frame)
                _ = BackAsync(observed);
        }

        private async Task BackAsync(ComposeSurface<NavigationSurfaceFrame>.Observation observed)
        {
            _handlingBack = observed.Frame;
            try
            {
                await _router.BackAsync(_owner._window, NavigationRequestSource.HostBack, observed.ModalId);
            }
            catch (Exception failure)
            {
                _onBackFailure(failure);
            }
            finally
            {
                if (_handlingBack == observed.Frame)
                    _handlingBack = null;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_owner._current == this)
                _owner._current = null;
            // A destroyed activity cannot produce another frame. Stop native reads and wake any
            // pending render before draining the presenter, then drop the lease attachments.
            _renderer.Dispose();
            if (_attachment is not null)
                await _attachment.DisposeAsync();
            _surface.Dispose();
        }
    }
}
