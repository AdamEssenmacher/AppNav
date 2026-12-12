using AdamE.AppNav;
using AdamE.AppNav.Leases;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using AdamE.AppNav.SwiftUI;
using Foundation;
using UIKit;

UIApplication.Main(args, null, typeof(App));

[Register("App")]
public sealed class App : UIApplicationDelegate;

[Register("ProofScene")]
public sealed class ProofScene : UIWindowSceneDelegate
{
    public override UIWindow? Window { get; set; }

    public override async void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        try
        {
            Window = new UIWindow((UIWindowScene)scene);
            await new Scenario().RunAsync(Window).WaitAsync(TimeSpan.FromMinutes(2));
            Console.WriteLine("APPNAV PASSED");
        }
        catch (Exception error)
        {
            Console.WriteLine("APPNAV FAILED " + error);
        }
    }
}

internal sealed partial class Scenario : IAppNavigationPlanner
{
    private sealed record Page(string Name) : AppRoute;
    private readonly List<Screen> _screens = [];
    private readonly List<NavigationReconciliationSource> _reports = [];
    private NavigationState _target = NavigationState.Empty;
    private Action? _onMount;
    private Action? _onAppearance;
    private Action? _onWillAppear;

    public ValueTask<NavigationPlan> CreatePlanAsync(NavigationPlanningContext context,
        CancellationToken cancellationToken = default) => new(new NavigationPlan(_target));

    public async Task RunAsync(UIWindow window)
    {
        await CheckRetryAsync(window);
        var host = new SwiftUIHost<RouteEntryLease>(
            new NavigationTopology("main", "pages").WithModal("sheet", NavigationModalPlacement.OverAnyEntry)
                .WithOwnedModal("owned", _ => "Detail"),
            new NavigationTopologySupport(4), lease => lease, Mount);
        host.Presenter.ReconciliationRequested += (_, args) => _reports.Add(args.Reconciliation.Source);
        await using var router = RouterNavigatorFactory.Create(new RouteTableBuilder().Build(), this, host.Presenter);
        var home = Stack("Home");
        var detail = Stack("Home", "Detail");
        var sheet = detail.WithWindow(detail.ActiveWindow!.PushModal(
            new ModalNode("sheet", new RouteEntry("editor", new Page("Editor")))));

        Screen previous;
        await using (var first = await host.AttachAsync(window))
        {
            window.MakeKeyAndVisible();
            await router.RefreshAsync();
            await NavigateAsync(home);
            var root = _screens.Single();
            Visible(root, first);

            using (var appRoot = new UIViewController())
            using (var occupied = new UIWindow(window.WindowScene!) { RootViewController = appRoot })
            {
                bool refused = false;
                try
                {
                    await host.AttachAsync(occupied);
                }
                catch (InvalidOperationException)
                {
                    refused = true;
                }
                Check(refused && occupied.RootViewController == appRoot, "Host-owned root");
                Visible(root, first);
            }

            // Cancel after the pushed screen has actually appeared. Both mounts must
            // survive until the old controller is back and rollback has been verified.
            using var cancel = new CancellationTokenSource();
            _onAppearance = cancel.Cancel;
            try
            {
                await NavigateAsync(detail, cancel.Token);
                throw new InvalidOperationException("Navigation did not cancel.");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                Visible(root, first);
                Check(_screens[^1].Released && ReferenceEquals(router.CurrentState, home), "Rollback");
                Console.WriteLine("APPNAV ROLLBACK");
                await _screens[^1].Lease.Released.WaitAsync(TimeSpan.FromSeconds(5));
            }

            // Async work started by a mount inherits the current presentation turn.
            // Reject it without closing the scene, even after it yields to the UI thread.
            Task? nested = null;
            _onMount = () => nested = CheckNestedAsync(first);
            await NavigateAsync(detail);
            await (nested ?? throw new InvalidOperationException("Missing mount callback"));
            Visible(_screens[^1], first);
            await CheckMovesAsync(router, first);
            var original = Active("Detail");
            Visible(original, first);
            var changed = home.WithWindow(new WindowNode("main", new StackNode("pages", [
                new RouteEntry("Home", new Page("Home")), new RouteEntry("Detail", new Page("Changed"))
            ])));
            await NavigateAsync(changed);
            var changedScreen = _screens[^1];
            Visible(changedScreen, first);
            Check(original.Released && original.Lease != changedScreen.Lease, "Same-id replacement");
            await NavigateAsync(detail);
            var item = _screens[^1];
            await NavigateAsync(sheet);
            Visible(_screens[^1], first);
            await router.RefreshAsync();
            Visible(_screens[^1], first);
            item = _screens[^2];
            await router.BackAsync(expectedModalEntryId: "editor");
            Visible(item, first);
            Check(_screens[^1].Released && first.Window.RootViewController!.PresentedViewController is null,
                "Sheet still mounted");
            await router.RefreshAsync();
            previous = _screens[^1];
            Visible(previous, first);
            Check(item.Released && item.Lease == previous.Lease, "Refresh did not reuse the lease");

            var closing = first.DisposeAsync().AsTask();
            await Task.WhenAll(closing, first.DisposeAsync().AsTask()).WaitAsync(TimeSpan.FromSeconds(5));
            Check(window.RootViewController is null && _screens.All(screen => screen.Released),
                "Teardown after a rejected nested callback");
        }

        Check(previous.Released && !previous.Lease.Released.IsCompleted, "Scene disposal retired the model");
        Console.WriteLine("APPNAV RECREATING");
        await using var replacement = await host.AttachAsync(window);
        await router.RefreshAsync();
        var current = _screens[^1];
        Visible(current, replacement);
        Check(current.Lease == previous.Lease && current != previous, "Scene replacement");
        Check(_reports.Count == 0, "Programmatic reports");
        if (Environment.GetEnvironmentVariable("APPNAV_GESTURES") == "1")
        {
            await NavigateAsync(sheet);
            Console.WriteLine("APPNAV DISMISS SHEET");
            await WaitForAsync(detail);
            Check(_reports.SequenceEqual([NavigationReconciliationSource.ModalDismissed]), "Sheet report");
            await router.RefreshAsync();
            Console.WriteLine("APPNAV SWIPE BACK");
            await WaitForAsync(home);
            Check(_reports.SequenceEqual([NavigationReconciliationSource.ModalDismissed,
                NavigationReconciliationSource.HostBack]), "Pop report");
            await NavigateAsync(detail);
            Visible(_screens[^1], replacement);
        }

        await router.BackAsync();
        Check(router.CurrentState.Equals(home), "Back");
        await NavigateAsync(NavigationState.Empty);
        Check(_screens.All(screen => screen.Released), "Empty frame retained screens");

        await NavigateAsync(home);
        var appearing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _onWillAppear = () => appearing.TrySetResult();
        var interrupted = NavigateAsync(detail);
        await appearing.Task.WaitAsync(TimeSpan.FromSeconds(5));
        // Replace the host while the old controller is mid-transition. No render
        // completion may arrive after the window is handed to the new root.
        await using var last = await host.AttachAsync(window);
        try
        {
            await interrupted;
            throw new InvalidOperationException("A disconnected transaction committed.");
        }
        catch (AggregateException failure) when (failure.InnerExceptions.Count == 2 &&
            failure.InnerExceptions.All(error => error is ObjectDisposedException))
        {
            Check(_screens.All(screen => screen.Released), "Teardown did not drain both frames");
            Check(router.CurrentState.Equals(home), "Disconnected navigation committed");
        }
        await router.RefreshAsync();
        await replacement.DisposeAsync();
        Visible(_screens[^1], last);
        await NavigateAsync(detail);
        await NavigateAsync(sheet);
        await last.DisposeAsync();
        Check(window.WindowScene is not null && window.RootViewController is null &&
            _screens.All(screen => screen.Released), "Terminal teardown");

        async Task CheckNestedAsync(SwiftUIScene scene)
        {
            await Task.Yield();
            Check(NSThread.IsMain, "Nested callback thread");
            await ExpectRejectionAsync(() => scene.DisposeAsync().AsTask());
            await ExpectRejectionAsync(() => host.AttachAsync(window));
            Check(window.RootViewController == scene.Root, "Rejected teardown replaced the root");
        }

        static async Task ExpectRejectionAsync(Func<Task> operation)
        {
            try
            {
                await operation();
            }
            catch (InvalidOperationException)
            {
                return;
            }
            throw new InvalidOperationException("A nested lifecycle request succeeded.");
        }

        Task NavigateAsync(NavigationState state, CancellationToken token = default) =>
            NavigateToAsync(router, state, token);

        async Task WaitForAsync(NavigationState expected)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            while (!router.CurrentState.Equals(expected))
                await Task.Delay(20, deadline.Token);
        }
    }

    private static async Task CheckRetryAsync(UIWindow window)
    {
        // Simulate a native close that fails once. Overlapping callers share its failure.
        using var root = new UIViewController();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        int releases = 0;
        var scene = new SwiftUIScene(window, root, () => { },
            () => ++attempts == 1 ? failed.Task : Task.CompletedTask, root, _ => releases++);
        var first = scene.DisposeAsync().AsTask();
        var second = scene.DisposeAsync().AsTask();
        failed.SetException(new TimeoutException());
        try
        {
            await Task.WhenAll(first, second);
            throw new InvalidOperationException("Close failure was lost.");
        }
        catch (TimeoutException)
        {
            Check(first.IsFaulted && second.IsFaulted && attempts == 1 && releases == 0, "Shared close failure");
        }

        await scene.DisposeAsync();
        await scene.DisposeAsync();
        Check(attempts == 2 && releases == 1, "Close retry");
    }

    private Task NavigateToAsync(IRouterNavigator router, NavigationState state, CancellationToken token)
    {
        _target = state;
        return router.NavigateAsync(RouterNavigationRequest.FromRoute(new Page("Go"),
            NavigationRequestSource.InAppCommand), token);
    }

    private static NavigationState Stack(params string[] ids) => new([
        new WindowNode("main", new StackNode("pages", ids.Select(id => new RouteEntry(id, new Page(id)))))
    ]);

    private Screen Mount(RouteEntry entry, RouteEntryLease lease)
    {
        Check(NSThread.IsMain, "Mount thread");
        _onMount?.Invoke();
        _onMount = null;
        var screen = new Screen(lease, _onAppearance, _onWillAppear)
        {
            Title = entry.Id,
            View = new UILabel
            {
                Text = entry.Id,
                TextAlignment = UITextAlignment.Center,
                BackgroundColor = UIColor.SystemBackground
            }
        };
        _onAppearance = null;
        _onWillAppear = null;
        _screens.Add(screen);
        return screen;
    }

    private static void Visible(Screen screen, SwiftUIScene scene) =>
        Check(!screen.Released && screen.ViewIfLoaded?.Window == scene.Window, "Unexpected visible screen");

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Screen(RouteEntryLease lease, Action? appeared, Action? appearing) : UIViewController
    {
        public RouteEntryLease Lease { get; } = lease;
        public bool Released { get; private set; }

        private bool _appeared;

        public override void ViewWillAppear(bool animated)
        {
            base.ViewWillAppear(animated);
            appearing?.Invoke();
        }

        public override void ViewDidDisappear(bool animated)
        {
            base.ViewDidDisappear(animated);
            _appeared = false;
        }

        public override void ViewDidAppear(bool animated)
        {
            base.ViewDidAppear(animated);
            _appeared = true;
            appeared?.Invoke();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Check(NSThread.IsMain && !Released && !_appeared && ViewIfLoaded?.Window is null, "Screen disposal");
                Released = true;
            }

            base.Dispose(disposing);
        }
    }
}
