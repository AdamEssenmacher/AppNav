using AdamE.AppNav.Leases;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Activity;

namespace AdamE.AppNav.Compose.Tests;

[Activity(MainLauncher = true, Name = "dev.adame.appnav.tests.MainActivity")]
public sealed partial class MainActivity : ComponentActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _ = ExerciseAsync();
    }

    private static Session? _recreated;

    private async Task ExerciseAsync()
    {
        try
        {
            if (_recreated is null)
            {
                await VerifyTransactionsAsync();
                await new Session().VerifyLifetimeAsync(this);
                await new Session().VerifyMovesAsync(this);
                _recreated = new Session();
                await _recreated.ShowInitialAsync(this);
                Recreate();
                return;
            }

            var session = _recreated;
            _recreated = null;
            await session.VerifyReplacementAsync(this);
            Android.Util.Log.Info("AppNavSmoke", $"Passed {Intent?.GetStringExtra("testId")}");
        }
        catch (Exception failure)
        {
            Android.Util.Log.Error("AppNavSmoke", failure.ToString());
        }
        Finish();
    }

    private sealed record Page(string Name) : AppRoute;

    private sealed partial class Session : IAppNavigationPlanner
    {
        private readonly List<RouteEntryLease> _models = [];
        private readonly ComposePresenter<RouteEntryLease> _presenter;
        private readonly IRouterNavigator _router;
        private readonly TaskCompletionSource _failure = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<TextView> _views = [];

        public Session()
        {
            _presenter = new ComposePresenter<RouteEntryLease>(
                new NavigationTopology("main", "pages").WithModal("sheet", NavigationModalPlacement.OverAnyEntry),
                new NavigationTopologySupport(5),
                lease =>
                {
                    _models.Add(lease);
                    return lease;
                });
            _router = RouterNavigatorFactory.Create(new RouteTableBuilder().Build(), this, _presenter.Presenter,
                new RouterNavigatorFactoryOptions { InitialState = Stack("detail") });
        }

        private static NavigationState Stack(string detail) => new([new WindowNode("main", new StackNode("pages",
            [new RouteEntry("a", new Page("home")), new RouteEntry("b", new Page(detail))]))]);

        public ValueTask<NavigationPlan> CreatePlanAsync(NavigationPlanningContext context,
            CancellationToken cancellationToken = default)
        {
            if (_destination is not null)
                return new(new NavigationPlan(_destination));

            var state = Stack("changed");
            return new(new NavigationPlan(state.WithWindow(state.ActiveWindow!.PushModal(
                new ModalNode("sheet", new RouteEntry("m", new Page("modal")))))));
        }

        private ValueTask<IAsyncDisposable> AttachAsync(MainActivity activity) =>
            _presenter.AttachAsync(activity, _router, (entry, lease) =>
            {
                Check(lease.Entry.Id == entry.Id);
                _onMount?.Invoke();
                var view = new TextView(activity) { Text = ((Page)entry.Route).Name };
                _views.Add(view);
                return view;
            }, failure => _failure.TrySetException(failure));

        public async Task ShowInitialAsync(MainActivity activity)
        {
            await using var host = await AttachAsync(activity);
            var pending = _router.RefreshAsync();
            while (_views.Count == 0 && !pending.IsCompleted)
                await Task.Yield();
            Check(!pending.IsCompleted);
            await using var next = await AttachAsync(activity).AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            await pending;
            Check(_models.Count == 2 && _views.Count == 2 && _views[^1].IsShown);
            await _router.RefreshAsync();
            await host.DisposeAsync();
            Check(_models.Count == 2 && _views.Count == 4 && _views[^1].IsShown);
        }

        public async Task VerifyReplacementAsync(MainActivity activity)
        {
            await using var router = _router;
            await using var host = await AttachAsync(activity);
            await router.RefreshAsync();
            Check(_models.Count == 2 && _views.Count == 6 && _views[^1].IsShown);
            await router.NavigateAsync(RouterNavigationRequest.FromRoute(new Page("changed"), NavigationRequestSource.InAppCommand));
            await _models[1].Released.WaitAsync(TimeSpan.FromSeconds(5));
            Check(_models.Count == 4 && _views[^1].Text == "modal" && _views[^1].IsShown);

            activity.OnBackPressedDispatcher.OnBackPressed();
            await WaitForBackAsync(_models[3]);
            Check(router.CurrentState == Stack("changed") && _views[^2].IsShown);
            activity.OnBackPressedDispatcher.OnBackPressed();
            await WaitForBackAsync(_models[2]);
            Check(router.CurrentState.ActiveWindow!.Root is StackNode { Entries.Count: 1 });
        }

        private async Task WaitForBackAsync(RouteEntryLease departed)
        {
            var timeout = Task.Delay(TimeSpan.FromSeconds(5));
            var result = await Task.WhenAny(departed.Released, _failure.Task, timeout);
            if (result == timeout)
                throw new TimeoutException($"Back did not release {departed.Entry.Id}.");
            await result;
        }
    }

    private async Task VerifyTransactionsAsync()
    {
        using var first = new TextView(this) { Text = "First" };
        using var top = new TextView(this) { Text = "Top" };
        using var replacement = new TextView(this) { Text = "Replacement" };
        var back = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var surface = new ComposeSurface<object>(this, observed => back.TrySetResult(observed.Frame));
        var frame = new object();
        var screens = new Dictionary<string, View> { ["a"] = first, ["b"] = top };
        var initial = surface.Prepare(frame, ["a", "b"], null, screens);
        await initial.ApplyAsync(default);
        Check(surface.Visible?.Frame == frame && top.IsShown);
        initial.Commit();

        var refresh = surface.Prepare(new object(), ["a", "b"], null,
            new Dictionary<string, View> { ["a"] = first, ["b"] = replacement });
        await refresh.ApplyAsync(default);
        Check(!top.IsAttachedToWindow && replacement.IsShown);
        await refresh.RollbackAsync();
        Check(surface.Visible?.Frame == frame && top.IsShown && !replacement.IsAttachedToWindow);
        OnBackPressedDispatcher.OnBackPressed();
        Check(!back.Task.IsCompleted);
        refresh.CompleteRollback();

        using var cancellation = new CancellationTokenSource();
        var pop = surface.Prepare(new object(), ["a"], null, screens);
        var pending = pop.ApplyAsync(cancellation.Token);
        cancellation.Cancel();
        try
        {
            await pending;
            throw new InvalidOperationException("Unacknowledged pop committed.");
        }
        catch (System.OperationCanceledException)
        {
            await pop.RollbackAsync();
            Check(surface.Visible?.Frame == frame && top.IsShown);
            pop.CompleteRollback();
        }

        OnBackPressedDispatcher.OnBackPressed();
        Check(await back.Task.WaitAsync(TimeSpan.FromSeconds(5)) == frame);
        var closing = surface.Prepare(new object(), ["a"], null, screens);
        var rendering = closing.ApplyAsync(default);
        surface.Dispose();
        try
        {
            await rendering;
            throw new InvalidOperationException("Closing did not interrupt the render.");
        }
        catch (ObjectDisposedException)
        {
            Check(!top.IsAttachedToWindow && surface.Visible is null);
        }
    }

    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("The rendered frame did not match the expected activity state.");
    }
}
