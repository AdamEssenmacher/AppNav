using AdamE.AppNav.Leases;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    [Fact]
    public async Task EqualEntriesKeepTheirScreensUntilRefreshWhichKeepsOnlyTheModels()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, Stack("home"), WithModal(Stack("home", "Home")));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var home = Assert.Single(renderer.Mounts);
        await NavigateAsync(router, Token);
        Assert.Same(home, renderer.Prepared["home"]);
        Assert.Equal(3, renderer.Mounts.Count);
        var original = renderer.Prepared;
        await router.RefreshAsync(Token);
        Assert.Equal(3, renderer.Models.Count);
        foreach (var (id, screen) in original)
        {
            Assert.Equal(1, screen.Disposals);
            Assert.NotSame(screen, renderer.Prepared[id]);
            Assert.Same(screen.Model, renderer.Prepared[id].Model);
            Assert.False(screen.Model.Lease.IsRetired);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovingBetweenStackAndModalSharesTheModelAndKeepsTheOriginalForRollback(bool toModal)
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        var stack = Stack("home", "detail");
        var home = Stack("home");
        var entry = ((StackNode)stack.ActiveWindow!.Root!).Top;
        var modal = home.WithWindow(home.ActiveWindow!.PushModal(new ModalNode("sheet", entry)));
        await using var router = Router(presenter, toModal ? stack : modal, toModal ? modal : stack);
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var before = renderer.Native.Shown;
        var original = renderer.Prepared;
        var detail = original["detail"];

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        renderer.Native.Applying = _ =>
        {
            stop.Cancel();
            return ValueTask.CompletedTask;
        };
        renderer.Native.CompletingRollback = () =>
            Assert.All(renderer.Mounts, screen => Assert.Equal(0, screen.Disposals));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NavigateAsync(router, stop.Token));
        Assert.Same(before, renderer.Native.Shown);
        var abandoned = renderer.Prepared["detail"];
        Assert.NotSame(detail, abandoned);
        Assert.Same(detail.Model, abandoned.Model);
        Assert.Equal(1, abandoned.Disposals);
        Assert.Equal(0, detail.Disposals);

        renderer.Native.Applying = null;
        renderer.Native.Committing = () => Assert.Equal(0, detail.Disposals);
        await NavigateAsync(router, Token);
        var moved = renderer.Prepared["detail"];
        Assert.NotSame(detail, moved);
        Assert.NotSame(abandoned, moved);
        Assert.Same(detail.Model, moved.Model);
        Assert.False(detail.Model.Lease.IsRetired);
        Assert.Equal(1, detail.Disposals);
        Assert.Equal(0, moved.Disposals);
        Assert.Same(original["home"], renderer.Prepared["home"]);
        Assert.Equal(2, renderer.Models.Count);
    }

    [Theory]
    [InlineData(0, "a", "home", "b")]
    [InlineData(1, "home", "b", "a")]
    [InlineData(1, "home", "new", "a", "b")]
    public async Task AStackMoveKeepsTheUnchangedPrefixAndTheModal(int prefix, params string[] destination)
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        string[] initial = ["home", "a", "b"];
        await using var router = Router(presenter, WithModal(Stack(initial)), WithModal(Stack(destination)));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var original = renderer.Prepared;
        await NavigateAsync(router, Token);

        Assert.Same(original["modal"], renderer.Prepared["modal"]);
        for (int index = 0; index < initial.Length; index++)
        {
            string id = initial[index];
            var old = original[id];
            var current = renderer.Prepared[id];
            Assert.Same(old.Model, current.Model);
            Assert.False(old.Model.Lease.IsRetired);
            Assert.Equal(0, current.Disposals);
            if (index < prefix)
            {
                Assert.Same(old, current);
            }
            else
            {
                Assert.NotSame(old, current);
                Assert.Equal(1, old.Disposals);
            }
        }
    }

    [Theory]
    [InlineData("parent")]
    [InlineData("replacement")]
    public async Task AChangedParentRemountsAnEqualChildAtTheSameIndex(string id)
    {
        var initial = Stack("home", "parent", "detail");
        var destination = new NavigationState([new WindowNode("window", new StackNode("pages",
        [
            new RouteEntry("home", new Page("home")),
            new RouteEntry(id, new Page("changed")),
            new RouteEntry("detail", new Page("detail")),
        ]))]);
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, initial, destination);
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var original = renderer.Prepared;
        await NavigateAsync(router, Token);

        Assert.Same(original["home"], renderer.Prepared["home"]);
        Assert.NotSame(original["parent"].Model, renderer.Prepared[id].Model);
        Assert.NotSame(original["detail"], renderer.Prepared["detail"]);
        Assert.Same(original["detail"].Model, renderer.Prepared["detail"].Model);
        Assert.Equal(1, original["detail"].Disposals);
        Assert.False(original["detail"].Model.Lease.IsRetired);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReuseRequiresBothTheRecordedMountAndTheObservationToMatchTheTargetPosition(bool moved)
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        var stack = Stack("home", "detail");
        var home = Stack("home");
        var entry = ((StackNode)stack.ActiveWindow!.Root!).Top;
        var modal = home.WithWindow(home.ActiveWindow!.PushModal(new ModalNode("sheet", entry)));
        await using var router = Router(presenter, stack, moved ? modal : stack);
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var detail = renderer.Prepared["detail"];
        renderer.Native.Shown = new NavigationSurfaceSnapshot(renderer.Native.Shown!.Frame, ["home"], "detail");
        await NavigateAsync(router, Token);
        Assert.NotSame(detail, renderer.Prepared["detail"]);
        Assert.Same(detail.Model, renderer.Prepared["detail"].Model);
        Assert.Equal(1, detail.Disposals);
    }

    [Fact]
    public async Task RecreatedHostHasItsOwnAttachmentAndSameIdReplacementWaitsForBothHosts()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        var changed = new NavigationState(
            [new WindowNode("window", new StackNode("pages", [new RouteEntry("home", new Page("changed"))]))]);
        await using var router = Router(presenter, Stack("home"), changed);
        using var first = renderer.CreateSurface();
        await using var oldAttachment = await presenter.AttachAsync(first);
        await router.RefreshAsync(Token);
        var original = Assert.Single(renderer.Mounts);

        var replacement = new Renderer();
        using var second = new ScreenSurface<Model, Screen>(renderer.Store, replacement);
        await using var newAttachment = await presenter.AttachAsync(second);
        await router.RefreshAsync(Token);
        var recreated = Assert.Single(replacement.Mounts);
        Assert.Same(original.Model, recreated.Model);
        Assert.Empty(replacement.Models);
        await NavigateAsync(router, Token);
        Assert.NotSame(original.Model, replacement.Prepared["home"].Model);
        Assert.Equal(1, recreated.Disposals);
        Assert.True(original.Model.Lease.IsRetired);
        Assert.False(original.Model.Lease.Released.IsCompleted);
        await oldAttachment.DisposeAsync();
        first.Dispose();
        first.Dispose();
        await original.Model.Lease.Released.WaitAsync(Token);
        Assert.Equal(1, original.Disposals);
        Assert.Equal(["model", "scope"], original.Model.Released);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("mount")]
    [InlineData("prepare")]
    [InlineData("apply")]
    public async Task FailedAttemptDropsOnlyStagedScreensAndCanRetry(string step)
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, Stack("home"), Stack("home", "a", "b"));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var home = Assert.Single(renderer.Mounts);
        var before = renderer.Native.Shown;
        renderer.Failure = step;
        renderer.Native.RollingBack = () => Assert.All(renderer.Mounts, mount => Assert.Equal(0, mount.Disposals));
        await Assert.ThrowsAsync<ApplicationException>(() => NavigateAsync(router, Token));
        Assert.Same(before, renderer.Native.Shown);
        Assert.Empty(router.History);
        Assert.Equal(0, home.Disposals);
        Assert.False(home.Model.Lease.IsRetired);
        Assert.All(renderer.Mounts.Skip(1), mount => Assert.Equal(1, mount.Disposals));
        Assert.Equal(3, renderer.Models.Count);
        foreach (var model in renderer.Models.Skip(1))
        {
            await model.Lease.Released.WaitAsync(Token);
            Assert.Contains("scope", model.Released);
        }

        renderer.Failure = null;
        await NavigateAsync(router, Token);
        Assert.Same(home, renderer.Prepared["home"]);
        Assert.Equal(5, renderer.Models.Count);
    }

    [Fact]
    public async Task CancelledRefreshDiscardsReplacementOnlyAfterRollback()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, Stack("home"));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var original = Assert.Single(renderer.Mounts);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        renderer.Native.Applying = _ =>
        {
            stop.Cancel();
            return ValueTask.CompletedTask;
        };
        renderer.Native.RollingBack = () => Assert.All(renderer.Mounts, mount => Assert.Equal(0, mount.Disposals));
        renderer.Native.CompletingRollback = () => Assert.All(renderer.Mounts, mount => Assert.Equal(0, mount.Disposals));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => router.RefreshAsync(stop.Token));
        Assert.Equal(1, renderer.Native.Rollbacks);
        Assert.Equal(1, renderer.Native.CompletedRollbacks);
        Assert.Equal(0, original.Disposals);
        Assert.Equal(1, renderer.Prepared["home"].Disposals);
        Assert.Same(original.Model, renderer.Prepared["home"].Model);
        Assert.False(original.Model.Lease.IsRetired);
    }

    [Theory]
    [InlineData("throw")]
    [InlineData("mismatch")]
    [InlineData("read")]
    public async Task RollbackFailureHoldsBothSetsUntilTheHostStopsUsingThem(string failure)
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, Stack("home"), Stack("other"));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        renderer.Failure = "apply";
        renderer.Native.SkipRestore = failure == "mismatch";
        renderer.Native.RollingBack = () =>
        {
            if (failure == "throw")
                throw new ApplicationException();
            if (failure == "read")
                renderer.Native.Reading = () => throw new ApplicationException();
        };
        await Assert.ThrowsAsync<AggregateException>(() => NavigateAsync(router, Token));
        Assert.Equal(0, renderer.Native.CompletedRollbacks);
        if (failure == "mismatch")
            Assert.Equal("other", Assert.Single(renderer.Native.Shown!.StackEntryIds));
        Assert.All(renderer.Mounts, mount => Assert.Equal(0, mount.Disposals));
        var other = renderer.Prepared["other"].Model.Lease;
        Assert.True(other.IsRetired);
        Assert.False(other.Released.IsCompleted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));

        var replacement = new Renderer();
        using var second = new ScreenSurface<Model, Screen>(renderer.Store, replacement);
        await using var nextAttachment = await presenter.AttachAsync(second);
        await router.RefreshAsync(Token);
        var home = renderer.Mounts[0].Model;
        Assert.Same(home, replacement.Prepared["home"].Model);
        await NavigateAsync(router, Token);
        Assert.NotSame(other, replacement.Prepared["other"].Model.Lease);
        await attachment.DisposeAsync();
        Assert.True(home.Lease.IsRetired);
        Assert.False(home.Lease.Released.IsCompleted);
        Assert.False(other.Released.IsCompleted);
        Assert.All(renderer.Mounts, mount => Assert.Equal(0, mount.Disposals));
        surface.Dispose();
        await other.Released.WaitAsync(Token);
        await home.Lease.Released.WaitAsync(Token);
        Assert.All(renderer.Mounts, mount => Assert.Equal(1, mount.Disposals));
        Assert.Equal(0, replacement.Prepared["other"].Disposals);
    }

    [Fact]
    public async Task UnverifiedRollbackPreventsReusingASurfaceEvenWithoutNewMounts()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, Stack("home", "detail"), Stack("home"));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        renderer.Failure = "apply";
        renderer.Native.SkipRestore = true;
        await Assert.ThrowsAsync<AggregateException>(() => NavigateAsync(router, Token));
        renderer.Failure = null;
        await using var retry = await presenter.AttachAsync(surface);
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        Assert.Equal(2, renderer.Mounts.Count);
        Assert.All(renderer.Mounts, mount => Assert.Equal(0, mount.Disposals));
    }

    [Fact]
    public async Task AcceptedNativeChangeReleasesOnlyDeparturesWithoutRenderingAgain()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, WithModal(Stack("home", "detail")));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var frame = renderer.Native.Shown!.Frame;
        renderer.Native.Shown = new NavigationSurfaceSnapshot(frame, ["home"], null);
        await attachment.ReportChangeAsync(frame);
        foreach (string id in new[] { "detail", "modal" })
        {
            var removed = renderer.Prepared[id];
            await removed.Model.Lease.Released.WaitAsync(Token);
            Assert.Equal(1, removed.Disposals);
        }
        Assert.Single(renderer.Native.Plans);
        Assert.Equal(0, renderer.Prepared["home"].Disposals);
        Assert.Equal(Stack("home"), router.CurrentState);
    }

    [Fact]
    public async Task TeardownErrorSurfacesThroughLeaseAndShutdownAfterOtherScreensAreReleased()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        var router = Router(presenter, Stack("home", "detail"), NavigationState.Empty);
        var failure = new ApplicationException();
        try
        {
            using var surface = renderer.CreateSurface();
            await using var attachment = await presenter.AttachAsync(surface);
            await router.RefreshAsync(Token);
            renderer.Prepared["detail"].Error = failure;
            await NavigateAsync(router, Token);
            Assert.Empty(renderer.Prepared);
            Assert.Same(NavigationState.Empty, router.CurrentState);
            Assert.All(renderer.Mounts, mount => Assert.Equal(1, mount.Disposals));
            Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(
                () => renderer.Models[1].Lease.Released.WaitAsync(Token)));
        }
        finally
        {
            Assert.Same(failure, await Assert.ThrowsAsync<ApplicationException>(() => router.DisposeAsync().AsTask()));
        }
        Assert.All(renderer.Models, model => Assert.Equal(["model", "scope"], model.Released));
    }

    [Fact]
    public async Task NavigationRebuildsAMissingScreenEvenWhenTheLeaseSurvives()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        await using var router = Router(presenter, Stack("home", "detail"), Stack("home", "detail"));
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var original = renderer.Prepared;
        renderer.Native.Shown = new NavigationSurfaceSnapshot(renderer.Native.Shown!.Frame, ["home"], null);
        await NavigateAsync(router, Token);
        Assert.Same(original["home"], renderer.Prepared["home"]);
        Assert.NotSame(original["detail"], renderer.Prepared["detail"]);
        Assert.Same(original["detail"].Model, renderer.Prepared["detail"].Model);
        Assert.Equal(1, original["detail"].Disposals);
    }

    [Fact]
    public async Task MissingScopeAndRetiredLeaseFailBeforeWritingTheSurface()
    {
        var presenter = Presenter();
        var renderer = new Renderer();
        var initial = Stack("home");
        await using var router = Router(presenter, initial);
        using var surface = renderer.CreateSurface();
        await using var attachment = await presenter.AttachAsync(surface);
        await Assert.ThrowsAsync<InvalidOperationException>(() => presenter.ApplyAsync(
            new NavigationPlan(initial), new NavigationPresentationContext(initial, "test"), Token).AsTask());
        Assert.Empty(renderer.Models);
        await router.RefreshAsync(Token);
        var original = Assert.Single(renderer.Mounts);
        original.Model.Lease.Retire();
        await Assert.ThrowsAsync<InvalidOperationException>(() => router.RefreshAsync(Token));
        Assert.Single(renderer.Mounts);
        Assert.Single(renderer.Native.Plans);
        Assert.Equal(0, original.Disposals);
        Assert.False(original.Model.Lease.Released.IsCompleted);
    }

    [Fact]
    public async Task UiThreadOwnsMountsAndTheModelCanDispatchCleanupExplicitly()
    {
        using var ui = new UiThread();
        var presenter = Presenter(ui.Dispatch);
        var renderer = new Renderer();
        var models = new ScreenModels<Model>(lease =>
        {
            Assert.Same(ui, SynchronizationContext.Current);
            var model = new Model(lease);
            lease.Own(() => ui.Dispatch(() =>
            {
                Assert.Same(ui, SynchronizationContext.Current);
                return model.Release("ui");
            }));
            return model;
        });
        await using var router = Router(presenter, Stack("home"), NavigationState.Empty);
        var surface = new ScreenSurface<Model, Screen>(models, renderer);
        try
        {
            await using var attachment = await presenter.AttachAsync(surface);
            await router.RefreshAsync(Token);
            var screen = Assert.Single(renderer.Mounts);
            Assert.Same(ui, screen.MountedOn);
            renderer.Native.Applying = async _ => await Task.Yield();
            await NavigateAsync(router, Token);
            await screen.Model.Lease.Released.WaitAsync(Token);
            Assert.Same(ui, screen.DisposedOn);
            Assert.Equal(["ui"], screen.Model.Released);
        }
        finally
        {
            await ui.Dispatch(() =>
            {
                surface.Dispose();
                return ValueTask.CompletedTask;
            });
        }
    }

    private sealed class Model(RouteEntryLease lease)
    {
        public RouteEntryLease Lease { get; } = lease;
        public List<string> Released { get; } = [];

        public ValueTask Release(string name)
        {
            Released.Add(name);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Screen(Model model) : IDisposable
    {
        public Model Model { get; } = model;
        public SynchronizationContext? MountedOn { get; } = SynchronizationContext.Current;
        public SynchronizationContext? DisposedOn { get; private set; }
        public int Disposals { get; private set; }
        public Exception? Error { get; set; }

        public void Dispose()
        {
            DisposedOn = SynchronizationContext.Current;
            Disposals++;
            if (Error is not null)
                throw Error;
        }
    }

    private sealed class Renderer : IScreenRenderer<Model, Screen>
    {
        public Surface Native { get; } = new();
        public List<Model> Models { get; } = [];
        public List<Screen> Mounts { get; } = [];
        public ScreenModels<Model> Store { get; }
        public IReadOnlyDictionary<string, Screen> Prepared { get; private set; } = new Dictionary<string, Screen>();
        public string? Failure { get; set; }

        public Renderer()
        {
            Store = new(lease =>
            {
                var model = new Model(lease);
                Models.Add(model);
                lease.Own(() => model.Release("scope"));
                if (Failure == "create" && lease.Entry.Id == "b")
                    throw new ApplicationException();
                lease.Own(() => model.Release("model"));
                return model;
            });
            Native.Applying = _ => Failure == "apply" ? throw new ApplicationException() : ValueTask.CompletedTask;
        }

        public ScreenSurface<Model, Screen> CreateSurface() => new(Store, this);

        public NavigationSurfaceSnapshot? Read() => Native.Read();

        public Screen Mount(RouteEntry entry, Model model)
        {
            if (Failure == "mount" && entry.Id == "b")
                throw new ApplicationException();
            var screen = new Screen(model);
            Mounts.Add(screen);
            return screen;
        }

        public INavigationSurfaceTransaction Prepare(
            NavigationSurfaceFrame frame,
            NavigationPlan plan,
            NavigationTopologyMatch? target,
            IReadOnlyDictionary<string, Screen> screens)
        {
            if (Failure == "prepare")
                throw new ApplicationException();
            Prepared = screens;
            return Native.Prepare(frame, plan, new NavigationPresentationContext(NavigationState.Empty, "test"), target);
        }
    }
}
