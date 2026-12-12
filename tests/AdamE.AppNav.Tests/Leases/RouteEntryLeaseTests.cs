using System.Threading.Tasks.Sources;
using AdamE.AppNav.Leases;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Leases;

public sealed class RouteEntryLeaseTests
{
    [Fact(Timeout = 30_000)]
    public async Task DetachingAndRecreatingViewsDoesNotReleaseAnEntryStillInState()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases scope = registry.Prepare(State(Entry("one")));
        RouteEntryLease lease = scope.GetOrOpen("one", out bool opened);
        Assert.True(opened);
        Assert.True(lease.TryAttach(out var first));
        first.Dispose();
        lease.Close();
        scope.Commit();

        RouteEntryLeases refresh = registry.Prepare(State(Entry("one")));
        Assert.Same(lease, refresh.GetOrOpen("one", out opened));
        Assert.False(opened);
        Assert.True(lease.TryAttach(out var second));
        Assert.True(lease.TryAttach(out var third));
        refresh.Commit();

        registry.Prepare(NavigationState.Empty).Commit();
        Assert.True(lease.IsRetired);
        Assert.False(lease.TryAttach(out var refused));
        Assert.Null(refused);
        second.Dispose();
        second.Dispose();
        Task shutdown = registry.ShutdownAsync();
        Assert.False(shutdown.IsCompleted);
        Assert.False(lease.Released.IsCompleted);
        third.Dispose();
        await shutdown.WaitAsync(TestContext.Current.CancellationToken);
        Assert.True(lease.Released.IsCompletedSuccessfully);
    }

    [Fact(Timeout = 30_000)]
    public async Task AFailedPresentationCanFinishSetupAfterRetirementAndReleaseInReverseOrder()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases scope = registry.Prepare(State(Entry("one")));
        RouteEntryLease lease = scope.GetOrOpen("one", out _);
        List<int> order = [];
        TaskCompletionSource paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lease.Own(() =>
        {
            order.Add(1);
            return ValueTask.CompletedTask;
        });
        scope.Abandon();
        Assert.True(lease.IsRetired);
        Task shutdown = registry.ShutdownAsync();
        Assert.False(shutdown.IsCompleted);
        lease.Own(async () =>
        {
            order.Add(2);
            paused.SetResult();
            await resume.Task;
        });

        lease.Close();
        lease.Close();
        await paused.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal([2], order);
        Assert.False(lease.Released.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => lease.Own(() => ValueTask.CompletedTask));
        Assert.Throws<InvalidOperationException>(() => lease.Track(Task.CompletedTask));
        resume.SetResult();
        await shutdown.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal([2, 1], order);
    }

    [Fact(Timeout = 30_000)]
    public async Task RetirementCancelsBeforeCleanupAndWaitsForAllWorkRegardlessOfOutcome()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases scope = registry.Prepare(State(Entry("one")));
        RouteEntryLease lease = scope.GetOrOpen("one", out _);
        TaskCompletionSource work = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource cancellation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = lease.RetiredToken.Register(() =>
        {
            lease.Track(work.Task);
            cancellation.SetResult();
        });
        lease.Track(Task.FromException(new FormatException()));
        lease.Track(Task.FromCanceled(new CancellationToken(canceled: true)));
        lease.Close();
        scope.Commit();

        lease.Retire();
        lease.Retire();
        await cancellation.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.False(lease.Released.IsCompleted);
        work.SetResult();
        await lease.Released.WaitAsync(TestContext.Current.CancellationToken);
        RouteEntryLeases again = registry.Prepare(State(Entry("one")));
        Assert.Same(lease, again.GetOrOpen("one", out bool opened));
        Assert.False(opened);
        again.Commit();
        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public async Task ParentRetirementCascadesAndWaitsForDescendantsToFinishCleanup()
    {
        RouteEntryLeaseRegistry registry = new();
        NavigationState state = State(Entry("a"), Entry("b"), Entry("c"), Entry("d"));
        RouteEntryLeases scope = registry.Prepare(state);
        RouteEntryLease parent = Open(scope, "a");
        RouteEntryLease child = Open(scope, "b", parent);
        RouteEntryLease grandchild = Open(scope, "c", child);
        Assert.True(grandchild.TryAttach(out var pin));
        List<string> order = [];
        foreach (RouteEntryLease lease in new[] { parent, child, grandchild })
        {
            lease.Own(async () =>
            {
                await Task.Yield();
                order.Add(lease.Entry.Id);
            });
        }
        scope.Commit();

        parent.Retire();
        Assert.True(child.IsRetired);
        Assert.True(grandchild.IsRetired);
        RouteEntryLeases again = registry.Prepare(state);
        Assert.Throws<InvalidOperationException>(() => again.GetOrOpen("d", out _, parent));
        again.Commit();
        Task shutdown = registry.ShutdownAsync();
        Assert.False(parent.Released.IsCompleted);
        Assert.False(child.Released.IsCompleted);
        pin.Dispose();
        await shutdown.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["c", "b", "a"], order);
    }

    [Fact(Timeout = 30_000)]
    public async Task CallbackFailuresAreVisibleOnReleaseAndShutdownEvenAfterTheEntryIsGone()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases scope = registry.Prepare(State(Entry("a"), Entry("b")));
        RouteEntryLease parent = Open(scope, "a");
        RouteEntryLease child = Open(scope, "b", parent);
        Exception cancel = new FormatException();
        Exception cleanup = new InvalidOperationException();
        Exception final = new ApplicationException();
        using var registration = child.RetiredToken.Register(() => throw cancel);
        child.Own(() => throw final);
        child.Own(() => ValueTask.FromException(cleanup));
        scope.Abandon();

        await parent.Released.WaitAsync(TestContext.Current.CancellationToken);
        AggregateException failure = await Assert.ThrowsAsync<AggregateException>(() => child.Released);
        Assert.Equal([cancel, cleanup, final], failure.InnerExceptions);
        Task shutdown = registry.ShutdownAsync();
        Assert.Same(shutdown, registry.ShutdownAsync());
        Assert.Same(failure, await Assert.ThrowsAsync<AggregateException>(() => shutdown));
        Assert.Throws<ObjectDisposedException>(() => registry.Prepare(NavigationState.Empty));
    }

    [Theory(Timeout = 30_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangedEntryWithTheSameIdReplacesTheOldLeaseOnlyOnSuccess(bool changeRoute)
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntry entry = Entry("id");
        NavigationState initial = State(entry);
        RouteEntryLeases first = registry.Prepare(initial);
        RouteEntryLease original = Open(first, "id");
        first.Commit();

        NavigationState changed = State(changeRoute
            ? entry.WithRoute(new Screen(2))
            : entry.WithMetadata(RouteMetadata.Empty.With(new RouteMetadataKey<int>("count"), 1)));
        RouteEntryLeases failed = registry.Prepare(changed);
        RouteEntryLease discarded = Open(failed, "id");
        Assert.True(discarded.TryAttach(out var pin));
        failed.Abandon();
        Assert.True(discarded.IsRetired);
        Assert.False(original.IsRetired);

        RouteEntryLeases retry = registry.Prepare(changed);
        RouteEntryLease replacement = Open(retry, "id");
        retry.Commit();
        Assert.True(original.IsRetired);
        Assert.NotSame(discarded, replacement);
        pin.Dispose();
        await discarded.Released.WaitAsync(TestContext.Current.CancellationToken);
        Assert.False(replacement.IsRetired);
        registry.Prepare(NavigationState.Empty).Commit();
        RouteEntryLeases reuse = registry.Prepare(changed);
        Assert.NotSame(replacement, Open(reuse, "id"));
        reuse.Commit();
        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public async Task RetentionIncludesInactiveWindowsBranchesBothColumnsAndModalContent()
    {
        RouteEntryLeaseRegistry registry = new();
        string[] ids = ["a", "A", "b", "m", "c"];
        RouteEntryLeases scope = registry.Prepare(State(ids.Select(Entry).ToArray()));
        RouteEntryLease[] leases = ids.Select(id => Open(scope, id)).ToArray();
        scope.Commit();

        static StackNode Stack(string id) => new(id, [Entry(id)]);
        BranchHostNode host = new("host", [
            new NavigationBranch("one", Stack("a")),
            new NavigationBranch("two", new SplitNode("split", Stack("A"), Stack("b")))
        ], "one");
        NavigationState moved = new([new WindowNode("empty"),
            new WindowNode("other", host, [new ModalNode("modal", Entry("m"), Stack("c"))])]);
        registry.Prepare(moved).Commit();
        RouteEntryLeases refresh = registry.Prepare(moved);
        foreach (RouteEntryLease lease in leases)
        {
            Assert.Same(lease, refresh.GetOrOpen(lease.Entry.Id, out bool opened));
            Assert.False(opened);
        }
        refresh.Abandon();
        Assert.All(leases, lease => Assert.False(lease.IsRetired));
        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public async Task OnlyOneConcurrentCallerOpensTheLeaseAndTheScopeExpires()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases scope = registry.Prepare(State(Entry("a")));
        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() =>
        {
            RouteEntryLease lease = scope.GetOrOpen("a", out bool opened);
            return (lease, opened);
        }, TestContext.Current.CancellationToken)));
        RouteEntryLease openedLease = Assert.Single(results, pair => pair.opened).lease;
        Assert.All(results, pair => Assert.Same(openedLease, pair.lease));
        openedLease.Close();
        scope.Commit();
        Assert.Throws<InvalidOperationException>(() => scope.GetOrOpen("a", out _));
        Assert.Throws<InvalidOperationException>(scope.Abandon);
        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public async Task RejectsAnUnknownEntryOrAnUnrelatedParentWithoutLeakingTheirIds()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases first = registry.Prepare(State(Entry("secret")));
        RouteEntryLease prior = Open(first, "secret");
        first.Commit();

        RouteEntryLeases scope = registry.Prepare(State(Entry("a"), Entry("b"), Entry("c")));
        Assert.DoesNotContain("secret", Assert.Throws<ArgumentException>(() =>
            scope.GetOrOpen("secret", out _)).Message);
        Assert.Throws<ArgumentNullException>(() => scope.GetOrOpen(null!, out _));
        Assert.Throws<ArgumentException>(() => scope.GetOrOpen("a", out _, prior));
        RouteEntryLease a = Open(scope, "a");
        RouteEntryLease b = Open(scope, "b");
        RouteEntryLease c = Open(scope, "c", a);
        Assert.Same(c, scope.GetOrOpen("c", out _, a));
        Assert.Throws<InvalidOperationException>(() => scope.GetOrOpen("c", out _, b));
        Assert.Throws<ArgumentNullException>(() => a.Track(null!));
        Assert.Throws<ArgumentNullException>(() => b.Own(null!));
        scope.Abandon();
        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public async Task AFailureComparingEntriesLeavesTheCommittedLeaseAndTheNextPresentationUsable()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntry entry = new("a", new FragileScreen(new ThrowingValue()));
        RouteEntryLeases scope = registry.Prepare(State(entry));
        RouteEntryLease active = Open(scope, "a");
        scope.Commit();

        RouteEntry replacement = entry.WithRoute(new FragileScreen(new ThrowingValue()));
        Assert.Throws<FormatException>(() => registry.Prepare(State(replacement)));
        Assert.False(active.IsRetired);
        RouteEntryLeases retry = registry.Prepare(State(entry));
        Assert.Same(active, retry.GetOrOpen("a", out _));
        retry.Commit();
        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public async Task AbandoningANewChildDoesNotRetireAnExistingParentOrBlockAnotherAttempt()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases initial = registry.Prepare(State(Entry("parent")));
        RouteEntryLease parent = Open(initial, "parent");
        initial.Commit();

        NavigationState target = State(Entry("parent"), Entry("child"));
        RouteEntryLeases attempt = registry.Prepare(target);
        RouteEntryLease abandoned = Open(attempt, "child", parent);
        Assert.True(abandoned.TryAttach(out var pin));
        attempt.Abandon();
        Assert.False(parent.IsRetired);
        Assert.True(abandoned.IsRetired);
        RouteEntryLeases retry = registry.Prepare(target);
        RouteEntryLease replacement = Open(retry, "child", parent);
        retry.Commit();

        registry.Prepare(State(Entry("child"))).Commit();
        Assert.True(parent.IsRetired);
        Assert.True(replacement.IsRetired);
        await replacement.Released.WaitAsync(TestContext.Current.CancellationToken);
        Task shutdown = registry.ShutdownAsync();
        Assert.False(parent.Released.IsCompleted);
        Assert.False(shutdown.IsCompleted);
        pin.Dispose();
        await shutdown.WaitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public async Task ShutdownRemembersOnlyTheFirstFailedLeaseAndWaitsForAllTheOthers()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases scope = registry.Prepare(State(Entry("a"), Entry("b")));
        RouteEntryLease first = Open(scope, "a");
        RouteEntryLease second = Open(scope, "b");
        Exception earlier = new FormatException();
        Exception later = new InvalidOperationException();
        first.Own(() => throw earlier);
        second.Own(() => throw later);
        Assert.True(second.TryAttach(out var pin));
        scope.Commit();
        first.Retire();
        Assert.Same(earlier, await Assert.ThrowsAsync<FormatException>(() =>
            first.Released.WaitAsync(TestContext.Current.CancellationToken)));

        Task shutdown = registry.ShutdownAsync();
        Assert.False(shutdown.IsCompleted);
        pin.Dispose();
        Assert.Same(later, await Assert.ThrowsAsync<InvalidOperationException>(() =>
            second.Released.WaitAsync(TestContext.Current.CancellationToken)));
        Assert.Same(earlier, await Assert.ThrowsAsync<FormatException>(() =>
            shutdown.WaitAsync(TestContext.Current.CancellationToken)));
    }

    private sealed record FragileScreen(ThrowingValue Value) : AppRoute;

    private sealed class ThrowingValue
    {
        public override bool Equals(object? obj) => throw new FormatException();
        public override int GetHashCode() => throw new FormatException();
    }

    [Fact(Timeout = 30_000)]
    public async Task EachCleanupStartsOnThePoolEvenAfterAnInlineContinuationOnADedicatedThread()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases scope = registry.Prepare(State(Entry("a")));
        RouteEntryLease lease = Open(scope, "a");
        DedicatedCompletion completion = new();
        AsyncLocal<string?> marker = new();
        bool onPool = false;
        string? inherited = null;
        lease.Own(() =>
        {
            inherited = marker.Value;
            return ValueTask.CompletedTask;
        });
        lease.Own(() =>
        {
            onPool = Thread.CurrentThread.IsThreadPoolThread;
            marker.Value = "previous cleanup";
            return ValueTask.CompletedTask;
        });
        lease.Own(() => new ValueTask(completion, 0));
        scope.Commit();

        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
        Assert.False(completion.ConsumedOnPool);
        Assert.True(onPool);
        Assert.Null(inherited);
    }

    // Complete after registration so the awaiter resumes inline on the dedicated thread.
    private sealed class DedicatedCompletion : IValueTaskSource
    {
        private ManualResetValueTaskSourceCore<bool> _core;

        public bool ConsumedOnPool { get; private set; }

        public ValueTaskSourceStatus GetStatus(short token) => _core.GetStatus(token);

        public void GetResult(short token)
        {
            ConsumedOnPool = Thread.CurrentThread.IsThreadPoolThread;
            _core.GetResult(token);
        }

        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
        {
            _core.OnCompleted(continuation, state, token, flags);
            new Thread(() => _core.SetResult(true)) { IsBackground = true }.Start();
        }
    }

    [Fact(Timeout = 30_000)]
    public async Task AnEqualChildKeepsItsOriginalParentWhenTheParentEntryChanges()
    {
        RouteEntryLeaseRegistry registry = new();
        RouteEntryLeases initial = registry.Prepare(State(Entry("a"), Entry("b")));
        RouteEntryLease parent = Open(initial, "a");
        RouteEntryLease child = Open(initial, "b", parent);
        initial.Commit();

        NavigationState changed = State(Entry("a").WithRoute(new Screen(2)), Entry("b"));
        RouteEntryLeases scope = registry.Prepare(changed);
        RouteEntryLease replacement = Open(scope, "a");
        Assert.Throws<InvalidOperationException>(() => scope.GetOrOpen("b", out _, replacement));
        Assert.Same(child, scope.GetOrOpen("b", out _));
        scope.Commit();
        Assert.True(child.IsRetired);
        Assert.False(replacement.IsRetired);
        await registry.ShutdownAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    private static RouteEntryLease Open(RouteEntryLeases scope, string id, RouteEntryLease? parent = null)
    {
        RouteEntryLease lease = scope.GetOrOpen(id, out bool opened, parent);
        Assert.True(opened);
        lease.Close();
        return lease;
    }

    private static RouteEntry Entry(string id) => new(id, new Screen(1));

    private static NavigationState State(params RouteEntry[] entries) =>
        new([new WindowNode("window", new StackNode("stack", entries))]);

    private sealed record Screen(int Number) : AppRoute;
}
