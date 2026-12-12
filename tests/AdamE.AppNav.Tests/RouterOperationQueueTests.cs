using System.Collections.Concurrent;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Tests.Presentation;
using Xunit;

namespace AdamE.AppNav.Tests;

public sealed class RouterOperationQueueTests
{
    [Fact(Timeout = 30_000)]
    public async Task OnlyTheLatestWaitingReportRunsBeforeTheOrdinaryOperationsInArrivalOrder()
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        ConcurrentQueue<string> order = new();
        Gate navigation = new();
        Gate report = new();
        Task<int> active = queue.RunAsync(async _ =>
        {
            await navigation.PauseAsync();
            order.Enqueue("navigation");
            return 1;
        }, timeout);
        await navigation.Started;

        Task<int> back = queue.RunAsync(_ => Record("back"), timeout);
        Task<bool> first = queue.RunReportAsync(CompletedReport(), () => Report("first"));
        Task<int> refresh = queue.RunAsync(_ => Record("refresh"), timeout);
        Task<bool> second = queue.RunReportAsync(CompletedReport(), () => Report("second"));
        Task<bool> latest = queue.RunReportAsync(CompletedReport(), async () =>
        {
            await report.PauseAsync();
            order.Enqueue("latest");
        });

        Assert.False(await first.WaitAsync(timeout));
        Assert.False(await second.WaitAsync(timeout));
        Assert.Empty(order);
        navigation.Resume();
        await report.Started;

        // A newer report can take the next turn but cannot replace one already running.
        Task<bool> next = queue.RunReportAsync(CompletedReport(), () => Report("next"));
        Assert.False(latest.IsCompleted);
        Assert.Equal(["navigation"], order);
        report.Resume();

        Assert.Equal(1, await active.WaitAsync(timeout));
        Assert.True(await latest.WaitAsync(timeout));
        Assert.True(await next.WaitAsync(timeout));
        await Task.WhenAll(back, refresh).WaitAsync(timeout);
        Assert.Equal(["navigation", "latest", "next", "back", "refresh"], order);

        ValueTask<int> Record(string name)
        {
            order.Enqueue(name);
            return ValueTask.FromResult(0);
        }

        ValueTask Report(string name)
        {
            order.Enqueue(name);
            return ValueTask.CompletedTask;
        }
    }

    [Theory(Timeout = 30_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReportHoldsItsTurnUntilTheLastHandlerUnwinds(bool throws)
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        ReportingPresenter presenter = new();
        ConcurrentQueue<string> order = new();
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEventSlim resume = new();
        var failure = new InvalidOperationException();
        Task<bool>? report = null;
        presenter.ReconciliationRequested += (_, arguments) =>
            report = queue.RunReportAsync(arguments, () =>
            {
                Assert.True(arguments.HandlersCompleted.IsCompletedSuccessfully);
                order.Enqueue("report");
                return ValueTask.CompletedTask;
            });
        presenter.ReconciliationRequested += (_, arguments) =>
        {
            entered.SetResult();
            try
            {
                resume.Wait(timeout);
                Assert.False(arguments.HandlersCompleted.IsCompleted);
                if (throws)
                    throw failure;
            }
            finally
            {
                order.Enqueue("unwound");
            }
        };
        presenter.ReconciliationRequested += (_, _) => order.Enqueue("last");

        Task raise = Task.Run(presenter.Report, timeout);
        await entered.Task.WaitAsync(timeout);
        Task<int> following = queue.RunAsync(_ =>
        {
            order.Enqueue("following");
            return ValueTask.FromResult(42);
        }, timeout);
        try
        {
            Assert.NotNull(report);
            Assert.False(report.IsCompleted);
            Assert.False(following.IsCompleted);
            Assert.Empty(order);
        }
        finally
        {
            resume.Set();
        }

        if (throws)
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => raise.WaitAsync(timeout)));
        else
            await raise.WaitAsync(timeout);
        Assert.True(await report.WaitAsync(timeout));
        Assert.Equal(42, await following.WaitAsync(timeout));
        if (throws)
            Assert.Equal(["unwound", "report", "following"], order);
        else
            Assert.Equal(["unwound", "last", "report", "following"], order);
    }

    [Fact(Timeout = 30_000)]
    public async Task AReportSupersededAfterItsTurnIsGrantedSkipsItsCallbackAndReleasesTheTurn()
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        ConcurrentQueue<string> order = new();
        Task<bool>? newer = null;

        // Hold the selected report at its event boundary and submit a newer report before admission.
        ReportingPresenter presenter = new();
        Task<bool>? selected = null;
        presenter.ReconciliationRequested += (_, arguments) =>
            selected = queue.RunReportAsync(arguments, () =>
            {
                order.Enqueue("selected");
                return ValueTask.CompletedTask;
            });
        presenter.ReconciliationRequested += (_, arguments) =>
        {
            Assert.False(arguments.HandlersCompleted.IsCompleted);
            newer = queue.RunReportAsync(CompletedReport(), () =>
            {
                order.Enqueue("newer");
                return ValueTask.CompletedTask;
            });
        };
        presenter.Report();
        Assert.NotNull(selected);

        Task<int> following = queue.RunAsync(_ =>
        {
            order.Enqueue("following");
            return ValueTask.FromResult(42);
        }, timeout);

        Assert.False(await selected.WaitAsync(timeout));
        Assert.NotNull(newer);
        Assert.True(await newer.WaitAsync(timeout));
        Assert.Equal(42, await following.WaitAsync(timeout));
        Assert.Equal(["newer", "following"], order);
    }

    [Fact(Timeout = 30_000)]
    public async Task CancellationBeforeSubmissionOrWhileWaitingSkipsTheOperationWithoutWaitingForTheRouter()
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        Gate gate = new();
        Task<bool> active = queue.RunReportAsync(CompletedReport(), gate.PauseAsync);
        await gate.Started;
        using var cancellation = new CancellationTokenSource();
        int calls = 0;
        Task<int> waiting = queue.RunAsync(Count, cancellation.Token);
        Task<int> following = queue.RunAsync(Count, timeout);
        cancellation.Cancel();
        Task<int> alreadyCancelled = queue.RunAsync(Count, cancellation.Token);

        await AssertCancelled(waiting, cancellation.Token);
        await AssertCancelled(alreadyCancelled, cancellation.Token);
        Assert.False(following.IsCompleted);
        Assert.Equal(0, calls);
        gate.Resume();
        Assert.True(await active.WaitAsync(timeout));
        Assert.Equal(1, await following.WaitAsync(timeout));
        Assert.Equal(2, await queue.RunAsync(Count, timeout).WaitAsync(timeout));

        ValueTask<int> Count(CancellationToken _) => ValueTask.FromResult(Interlocked.Increment(ref calls));
    }

    [Fact(Timeout = 30_000)]
    public async Task CancellationDuringAnOperationLeavesTheTurnAndTheResultToTheCallback()
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        using var cancellation = new CancellationTokenSource();
        Gate gate = new();
        Task<CancellationToken> active = queue.RunAsync(async token =>
        {
            await gate.PauseAsync();
            return token;
        }, cancellation.Token);
        await gate.Started;
        Task<bool> next = queue.RunReportAsync(CompletedReport(), () => ValueTask.CompletedTask);
        cancellation.Cancel();

        // A different router can run while this one is still busy.
        RouterOperationQueue other = new();
        Assert.True(await other.RunReportAsync(CompletedReport(), () => ValueTask.CompletedTask).WaitAsync(timeout));
        Assert.False(active.IsCompleted);
        Assert.False(next.IsCompleted);
        gate.Resume();
        Assert.Equal(cancellation.Token, await active.WaitAsync(timeout));
        Assert.True(await next.WaitAsync(timeout));
    }

    [Fact(Timeout = 30_000)]
    public async Task ExceptionsAndCallbackCancellationReachTheirCallersAndReleaseTheTurn()
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        Gate gate = new();
        var failure = new InvalidOperationException();
        Task<int> failed = queue.RunAsync<int>(async _ =>
        {
            await gate.PauseAsync();
            throw failure;
        }, timeout);
        await gate.Started;
        var reportFailure = new ArgumentException();
        Task<bool> report = queue.RunReportAsync(CompletedReport(), () => throw reportFailure);
        CancellationToken cancelled = new(canceled: true);
        Task<int> interrupted = queue.RunAsync(_ => ValueTask.FromCanceled<int>(cancelled), timeout);
        Task<int> following = queue.RunAsync(_ => ValueTask.FromResult(42), timeout);
        gate.Resume();

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => failed.WaitAsync(timeout)));
        Assert.Same(reportFailure, await Assert.ThrowsAsync<ArgumentException>(() => report.WaitAsync(timeout)));
        await AssertCancelled(interrupted, cancelled);
        Assert.Equal(42, await following.WaitAsync(timeout));
        await AssertCancelled(queue.RunReportAsync(CompletedReport(), () => ValueTask.FromCanceled(cancelled)), cancelled);
        Assert.True(await queue.RunReportAsync(CompletedReport(), () => ValueTask.CompletedTask).WaitAsync(timeout));
    }

    [Fact(Timeout = 30_000)]
    public async Task CancellationRacingWithHandoffNeverLosesOrDuplicatesATurn()
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        for (int i = 0; i < 32; i++)
        {
            using var cancellation = new CancellationTokenSource();
            Gate gate = new();
            int calls = 0;
            Task<bool> active = queue.RunReportAsync(CompletedReport(), gate.PauseAsync);
            await gate.Started;
            Task<int> racing = queue.RunAsync(_ => ValueTask.FromResult(Interlocked.Increment(ref calls)),
                cancellation.Token);
            Task<int> following = queue.RunAsync(_ => ValueTask.FromResult(Volatile.Read(ref calls)), timeout);

            // Resume schedules the release asynchronously. Either cancellation or admission can win.
            gate.Resume();
            cancellation.Cancel();
            Assert.True(await active.WaitAsync(timeout));
            int observed = await following.WaitAsync(timeout);
            try
            {
                Assert.Equal(1, await racing.WaitAsync(timeout));
                Assert.Equal(1, observed);
            }
            catch (OperationCanceledException exception) when (racing.IsCanceled)
            {
                Assert.Equal(cancellation.Token, exception.CancellationToken);
                Assert.Equal(0, observed);
            }
            Assert.Equal(observed, calls);
        }
    }

    [Fact(Timeout = 30_000)]
    public async Task EachCallbackRunsOffTheSubmittingStackWithItsOwnExecutionContext()
    {
        CancellationToken timeout = TestContext.Current.CancellationToken;
        RouterOperationQueue queue = new();
        Gate gate = new();
        AsyncLocal<string> caller = new() { Value = "active" };
        var context = new RecordingContext();
        using ThreadLocal<bool> submitting = new();
        SynchronizationContext? previous = SynchronizationContext.Current;
        Task<bool> idleReport;
        Task<string> active;
        Task<string> waiting;
        Task<bool> report;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            submitting.Value = true;
            idleReport = new RouterOperationQueue().RunReportAsync(CompletedReport(), () =>
            {
                Assert.False(submitting.Value);
                Assert.NotSame(context, SynchronizationContext.Current);
                return ValueTask.CompletedTask;
            });
            active = queue.RunAsync(async _ =>
            {
                bool onCaller = submitting.Value || SynchronizationContext.Current == context;
                await gate.PauseAsync();
                Assert.False(onCaller);
                return caller.Value;
            }, timeout);
            caller.Value = "waiting";
            waiting = queue.RunAsync(_ => ValueTask.FromResult(caller.Value), timeout);
            caller.Value = "report";
            report = queue.RunReportAsync(CompletedReport(), () =>
            {
                Assert.NotSame(context, SynchronizationContext.Current);
                Assert.Equal("report", caller.Value);
                return ValueTask.CompletedTask;
            });
        }
        finally
        {
            submitting.Value = false;
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await gate.Started;
        gate.Resume();
        Assert.True(await idleReport.WaitAsync(timeout));
        Assert.Equal("active", await active.WaitAsync(timeout));
        Assert.True(await report.WaitAsync(timeout));
        Assert.Equal("waiting", await waiting.WaitAsync(timeout));
        Assert.False(context.Posted);
    }

    private static NavigationReconciliationRequestedEventArgs CompletedReport()
    {
        ReportingPresenter presenter = new();
        NavigationReconciliationRequestedEventArgs? report = null;
        presenter.ReconciliationRequested += (_, arguments) => report = arguments;
        presenter.Report();
        Assert.NotNull(report);
        return report;
    }

    private sealed class RecordingContext : SynchronizationContext
    {
        public bool Posted { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            Posted = true;
            base.Post(d, state);
        }
    }

    private static async Task AssertCancelled(Task task, CancellationToken token)
    {
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task.WaitAsync(TestContext.Current.CancellationToken));
        Assert.True(task.IsCanceled);
        Assert.Equal(token, exception.CancellationToken);
    }

    private sealed class Gate
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task.WaitAsync(TestContext.Current.CancellationToken);

        public async ValueTask PauseAsync()
        {
            _started.SetResult();
            await _resume.Task.WaitAsync(TestContext.Current.CancellationToken);
        }

        public void Resume() => _resume.SetResult();
    }
}
