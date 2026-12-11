using System.Collections;
using System.Diagnostics;
using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.Tests.Routing;
using Microsoft.Extensions.Logging;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;

namespace AdamE.AppNav.Tests.Diagnostics;

// Activity listeners are process-wide, including listeners that deliberately throw.
[CollectionDefinition(DisableParallelization = true)]
public sealed class ActivityListenerCollection;

[Collection<ActivityListenerCollection>]
public sealed class NavigationDiagnosticOutputTests
{
    private static readonly DateTimeOffset Timestamp = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(2));

    private static NavigationDiagnosticEvent Event(string id = "op", LogLevel level = LogLevel.Debug) =>
        new(PlanningCompleted, id, "Planned.", Timestamp, level, new Dictionary<string, object?>
        {
            [NavigationDiagnosticDataKeys.WindowId] = "private",
            [NavigationDiagnosticDataKeys.DurationMs] = 1.5,
            ["OperationId"] = "shadow",
        });

    [Fact]
    public void AnEnabledLoggerAloneReceivesStructuredDataAndAFixedMessage()
    {
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics(NavigationDiagnosticDataMode.Full) { Logger = logger };

        diagnostics.Write(Event());
        diagnostics.Write(Event(level: LogLevel.Warning));

        Assert.Equal([LogLevel.Debug, LogLevel.Warning], logger.Checked);
        Assert.Equal(2, logger.Entries.Count);
        AssertLog(Event(), logger.Entries[0]);
        AssertLog(Event(level: LogLevel.Warning), logger.Entries[1]);
    }

    [Fact]
    public void RouteMatchingWithOnlyALoggerChecksEachLevelOnce()
    {
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics { Logger = logger };
        using var operation = diagnostics.BeginOperation("op");

        ResolveSettings(operation);

        Assert.Equal([LogLevel.Debug, LogLevel.Information], logger.Checked);
        Assert.Equal([(int)RouteMatchingStarted, (int)RouteMatched], logger.Entries.Select(e => e.Id.Id));
    }

    [Fact]
    public void RouteMatchingWithOnlyASampledTraceRecordsBothEvents()
    {
        using var listener = Listen(ActivitySamplingResult.AllData);
        using var operation = new NavigationDiagnostics().BeginOperation("op");
        var activity = Assert.IsType<Activity>(Activity.Current);

        ResolveSettings(operation);

        Assert.Equal([nameof(RouteMatchingStarted), nameof(RouteMatched)], activity.Events.Select(e => e.Name));
    }

    private static void ResolveSettings(NavigationDiagnostics.Operation operation)
    {
        var table = new RouteTableBuilder().Map("/settings", _ => new SettingsRoute()).Build();
        var request = RouterNavigationRequest.FromUri(new Uri("/settings", UriKind.Relative), NavigationRequestSource.Test);
        new NavigationRequestResolver(table).Resolve(request, operation);
    }

    [Fact]
    public void TheLoggerCannotReachTheMutableFieldsThroughSyncRoot()
    {
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics { Logger = logger };
        diagnostics.Write(Event());

        var fields = LogFields(Assert.Single(logger.Entries));
        Assert.False(fields is IList);
        Assert.False(fields is ICollection<KeyValuePair<string, object?>>);
        Assert.False(fields is ICollection);
        Assert.Equal(fields.First(), fields[0]);
    }

    [Fact]
    public void ChangesToSubscriptionsInIsEnabledTakeEffectOnTheNextWrite()
    {
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics { Logger = logger };
        List<string> calls = [];
        using var original = diagnostics.Subscribe(e => calls.Add("original " + e.OperationId));
        IDisposable? added = null;
        logger.Enabled = _ =>
        {
            original.Dispose();
            added ??= diagnostics.Subscribe(e => calls.Add("added " + e.OperationId));
            return false;
        };

        diagnostics.Write(Event("one"));
        diagnostics.Write(Event("two"));
        added?.Dispose();

        Assert.Equal(["original one", "added two"], calls);
    }

    [Fact]
    public void ADisabledLoggerAloneDoesNotCauseRedaction()
    {
        var logger = new Logger { Enabled = _ => false };
        var redactor = new Redactor();
        var diagnostics = new NavigationDiagnostics(redactor: redactor) { Logger = logger };

        diagnostics.Write(Event());

        Assert.Equal([LogLevel.Debug], logger.Checked);
        Assert.Empty(logger.Entries);
        Assert.Empty(redactor.Inputs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LoggerCallbacksCannotReenterOrInterruptDelivery(bool checkingLevel)
    {
        using var listener = Listen(ActivitySamplingResult.AllData);
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics { Logger = logger };
        using var operation = diagnostics.BeginOperation("op");
        var activity = Assert.IsType<Activity>(Activity.Current);
        List<NavigationDiagnosticEvent> received = [];
        using var subscription = diagnostics.Subscribe(received.Add);
        int attempts = 0;
        bool Fail()
        {
            if (++attempts == 1)
                diagnostics.Write(Event("nested"));
            throw new InvalidOperationException();
        }

        if (checkingLevel)
            logger.Enabled = _ => Fail();
        else
            logger.OnLog = () => Fail();

        operation.Write(Event());
        logger.Enabled = _ => true;
        logger.OnLog = null;
        diagnostics.Write(Event("next"));

        Assert.Equal(1, attempts);
        Assert.Equal(["op", "next"], received.Select(e => e.OperationId));
        AssertFields(received[0], Assert.Single(activity.Events).Tags);
        AssertLog(received[1], Assert.Single(logger.Entries));
    }

    [Fact]
    public void AnErrorLoggerReceivesFailureReportsEvenWhenNoObserverSucceeds()
    {
        var logger = new Logger { Enabled = level => level == LogLevel.Error };
        var diagnostics = new NavigationDiagnostics(NavigationDiagnosticDataMode.Full) { Logger = logger };
        using var throwing = diagnostics.Subscribe(_ => throw new InvalidOperationException("private"));

        diagnostics.Write(Event());

        Assert.Equal([LogLevel.Debug, LogLevel.Error], logger.Checked);
        var report = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, report.Level);
        Assert.Equal((int)DiagnosticObserverFailed, report.Id.Id);
        Assert.Equal(nameof(DiagnosticObserverFailed), report.Id.Name);
        Assert.Null(report.Exception);
        Assert.Equal("A diagnostic observer threw an exception.", report.Message);
        AssertFailureFields(LogFields(report));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidRedactionLeavesOnlyTheOriginalHeadersInBothOutputs(bool throws)
    {
        using var listener = Listen(ActivitySamplingResult.AllData);
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics(NavigationDiagnosticDataMode.Full, new InvalidRedactor(throws))
        {
            Logger = logger,
        };
        using var operation = diagnostics.BeginOperation("op");
        var activity = Assert.IsType<Activity>(Activity.Current);

        operation.Write(Event());

        var expected = new NavigationDiagnosticEvent(PlanningCompleted, "op", "Planned.", Timestamp, LogLevel.Debug);
        AssertLog(expected, Assert.Single(logger.Entries));
        AssertFields(expected, Assert.Single(activity.Events).Tags);
    }

    [Fact]
    public void ObserversLogsAndActivityEventsShareOneSafeRedactionPerDelivery()
    {
        using var listener = Listen(ActivitySamplingResult.AllData);
        var logger = new Logger();
        var redactor = new Redactor();
        var diagnostics = new NavigationDiagnostics(redactor: redactor) { Logger = logger };
        List<NavigationDiagnosticEvent> received = [];
        using var subscription = diagnostics.Subscribe(received.Add);
        using var throwing = diagnostics.Subscribe(_ => throw new InvalidOperationException("private"));

        using var operation = diagnostics.BeginOperation("op");
        var activity = Assert.IsType<Activity>(Activity.Current);
        operation.Write(Event());

        Assert.Equal("AdamE.AppNav", NavigationDiagnostics.ActivitySourceName);
        Assert.Equal("AdamE.AppNav", activity.Source.Name);
        Assert.Equal("AppNav.Navigation", activity.OperationName);
        Assert.Equal(ActivityKind.Internal, activity.Kind);
        Assert.Equal("op", activity.GetTagItem("OperationId"));
        Assert.Equal([PlanningCompleted, DiagnosticObserverFailed], received.Select(e => e.Kind));
        Assert.Equal(2, redactor.Inputs.Count);
        Assert.Single(redactor.Inputs[0].Data);
        Assert.Equal(1.5, redactor.Inputs[0].Data["durationMs"]);
        Assert.Single(redactor.Inputs[1].Data);
        Assert.Equal(PlanningCompleted, redactor.Inputs[1].Data["originalKind"]);
        var events = activity.Events.ToArray();
        Assert.Equal(2, events.Length);
        Assert.Equal(2, logger.Entries.Count);
        for (int i = 0; i < received.Count; i++)
        {
            var diagnostic = received[i];
            Assert.Single(diagnostic.Data);
            Assert.Equal($"changed {i + 1}", diagnostic.Data["reason"]);
            AssertLog(diagnostic, logger.Entries[i]);
            Assert.Equal(diagnostic.Kind.ToString(), events[i].Name);
            Assert.True(diagnostic.Timestamp.EqualsExact(events[i].Timestamp));
            AssertFields(diagnostic, events[i].Tags);
        }
    }

    [Fact]
    public void ATraceAloneCanReceiveAnObserverFailure()
    {
        using var listener = Listen(ActivitySamplingResult.AllData);
        var diagnostics = new NavigationDiagnostics(NavigationDiagnosticDataMode.Full);
        using var throwing = diagnostics.Subscribe(_ => throw new InvalidOperationException("private"));
        using var operation = diagnostics.BeginOperation("op");
        var activity = Assert.IsType<Activity>(Activity.Current);

        operation.Write(Event());

        var events = activity.Events.ToArray();
        Assert.Equal(2, events.Length);
        AssertFields(Event(), events[0].Tags);
        Assert.Equal(nameof(DiagnosticObserverFailed), events[1].Name);
        AssertFailureFields(events[1].Tags);
    }

    [Fact]
    public void InvalidOperationArgumentsAreRejectedWithoutAListener()
    {
        var diagnostics = new NavigationDiagnostics();
        Assert.Throws<ArgumentNullException>("operationId", () => diagnostics.BeginOperation(null!));
        Assert.Throws<ArgumentException>("operationId", () => diagnostics.BeginOperation(" "));
        using var operation = diagnostics.BeginOperation("op");
        Assert.Throws<ArgumentNullException>("diagnosticEvent", () => operation.Write(null!));
    }

    [Fact]
    public void WithoutAListenerWritesLeaveTheCallersActivityAlone()
    {
        using var parent = new Activity("foreign").Start();
        var redactor = new Redactor();
        var diagnostics = new NavigationDiagnostics(redactor: redactor);

        using (var operation = diagnostics.BeginOperation("op"))
        {
            Assert.Same(parent, Activity.Current);
            diagnostics.Write(Event());
            operation.Write(Event());
        }

        Assert.Same(parent, Activity.Current);
        Assert.False(parent.IsStopped);
        Assert.Empty(parent.Events);
        Assert.Empty(redactor.Inputs);
    }

    [Theory]
    [InlineData(ActivitySamplingResult.None)]
    [InlineData(ActivitySamplingResult.PropagationData)]
    public void SamplingWithoutDataSkipsRedactionAndEvents(ActivitySamplingResult sampling)
    {
        using var listener = Listen(sampling);
        using var parent = new Activity("foreign").Start();
        var redactor = new Redactor();
        var diagnostics = new NavigationDiagnostics(redactor: redactor);

        using (var operation = diagnostics.BeginOperation("op"))
        {
            var current = Assert.IsType<Activity>(Activity.Current);
            Assert.Equal(sampling == ActivitySamplingResult.None, ReferenceEquals(parent, current));
            operation.Write(Event());
            Assert.Null(current.GetTagItem("OperationId"));
            Assert.Empty(current.Events);
        }

        Assert.Same(parent, Activity.Current);
        Assert.Empty(redactor.Inputs);
    }

    [Fact]
    public void ADecliningSamplerCannotLeaveItsChildActivityCurrent()
    {
        using var parent = new Activity("foreign").Start();
        using var child = new Activity("sampler");
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NavigationDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
            {
                child.Start();
                return ActivitySamplingResult.None;
            },
        };
        ActivitySource.AddActivityListener(listener);
        var diagnostics = new NavigationDiagnostics();

        using (diagnostics.BeginOperation("op"))
        {
            Assert.Same(parent, child.Parent);
            Assert.Same(parent, Activity.Current);
        }
        Assert.Same(parent, Activity.Current);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnActivityStartedListenerCannotLeaveItsChildCurrent(bool stopOwned)
    {
        using var parent = new Activity("foreign").Start();
        var child = new Activity("listener");
        Activity? owned = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NavigationDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = activity =>
            {
                owned = activity;
                if (stopOwned)
                    activity.Stop();
                child.Start();
            },
        };
        ActivitySource.AddActivityListener(listener);
        var diagnostics = new NavigationDiagnostics();

        try
        {
            using (var operation = diagnostics.BeginOperation("op"))
            {
                Assert.NotNull(owned);
                Assert.Same(parent, owned.Parent);
                Assert.Equal(stopOwned, owned.IsStopped);
                Assert.Same(stopOwned ? parent : owned, child.Parent);
                Assert.Same(stopOwned ? parent : owned, Activity.Current);
                operation.Write(Event());
                if (stopOwned)
                    Assert.Empty(owned.Events);
                else
                    Assert.Single(owned.Events);
                Assert.Empty(child.Events);
                Assert.Empty(parent.Events);
            }
            Assert.Same(parent, Activity.Current);
        }
        finally
        {
            child.Dispose();
            Activity.Current = parent;
        }
    }

    [Fact]
    public void AnOperationStartedByAnObserverRemainsUntracedButCanWriteAfterTheCallback()
    {
        using var parent = new Activity("foreign").Start();
        List<Activity> started = [];
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NavigationDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = started.Add,
        };
        ActivitySource.AddActivityListener(listener);
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics { Logger = logger };
        List<NavigationDiagnosticEvent> received = [];
        NavigationDiagnostics.Operation? nested = null;
        using var subscription = diagnostics.Subscribe(e =>
        {
            received.Add(e);
            if (e.OperationId == "outer")
            {
                nested = diagnostics.BeginOperation("nested");
                nested.Write(Event("nested"));
            }
        });

        diagnostics.Write(Event("outer"));
        using (nested)
        {
            Assert.NotNull(nested);
            Assert.Single(received);
            Assert.Single(logger.Entries);
            nested.Write(Event("nested", LogLevel.Warning));
        }

        Assert.Empty(started);
        Assert.Empty(parent.Events);
        Assert.Same(parent, Activity.Current);
        Assert.Equal(["outer", "nested"], received.Select(e => e.OperationId));
        Assert.Equal(LogLevel.Warning, received[1].Severity);
        Assert.Equal(2, logger.Entries.Count);
        AssertLog(received[1], logger.Entries[1]);
    }

    [Fact]
    public void DisposingTheOuterOperationFirstKeepsTheInnerActiveThenRestoresTheHost()
    {
        using var listener = Listen(ActivitySamplingResult.AllData);
        using var parent = new Activity("foreign").Start();
        var diagnostics = new NavigationDiagnostics();
        using var outer = diagnostics.BeginOperation("outer");
        var first = Assert.IsType<Activity>(Activity.Current);
        using var inner = diagnostics.BeginOperation("inner");
        var second = Assert.IsType<Activity>(Activity.Current);

        outer.Dispose();
        Assert.True(first.IsStopped);
        Assert.Same(second, Activity.Current);
        inner.Write(Event("inner"));
        Assert.Single(second.Events);
        inner.Dispose();
        Assert.Same(parent, Activity.Current);
    }

    [Fact]
    public void DisposalDuringLoggingStopsTracingWithoutReleasingTheReentryGuard()
    {
        using var listener = Listen(ActivitySamplingResult.AllData);
        using var parent = new Activity("foreign").Start();
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics { Logger = logger };
        using var operation = diagnostics.BeginOperation("op");
        var activity = Assert.IsType<Activity>(Activity.Current);
        logger.OnLog = () =>
        {
            logger.OnLog = null;
            operation.Dispose();
            diagnostics.Write(Event("nested"));
        };

        operation.Write(Event());

        Assert.True(activity.IsStopped);
        Assert.Empty(activity.Events);
        Assert.Same(parent, Activity.Current);
        AssertLog(NavigationDiagnosticRedactors.Safe.Redact(Event()), Assert.Single(logger.Entries));
    }

    [Fact]
    public async Task OnlyTheMatchingOpenOperationRecordsTheEventEvenAcrossAnAwait()
    {
        using var listener = Listen(ActivitySamplingResult.AllDataAndRecorded);
        using var parent = new Activity("foreign").Start();
        var diagnostics = new NavigationDiagnostics();
        using var outer = diagnostics.BeginOperation("outer");
        var outerActivity = Assert.IsType<Activity>(Activity.Current);
        using var inner = diagnostics.BeginOperation("inner");
        var innerActivity = Assert.IsType<Activity>(Activity.Current);
        await Task.Yield();

        Assert.Same(outerActivity, innerActivity.Parent);
        Assert.Same(innerActivity, Activity.Current);
        outer.Write(Event("outer"));
        inner.Write(Event("inner"));
        diagnostics.Write(Event("inner"));
        inner.Write(Event("INNER"));
        inner.Dispose();
        Assert.Same(outerActivity, Activity.Current);

        List<NavigationDiagnosticEvent> received = [];
        using var subscription = diagnostics.Subscribe(received.Add);
        inner.Write(Event("inner"));
        outer.Write(Event("other"));
        outer.Dispose();
        Assert.Same(parent, Activity.Current);
        Assert.Equal(["inner", "other"], received.Select(e => e.OperationId));
        Assert.True(outerActivity.IsStopped);
        Assert.True(innerActivity.IsStopped);
        AssertFields(received[0], Assert.Single(innerActivity.Events).Tags);
        AssertFields(NavigationDiagnosticRedactors.Safe.Redact(Event("outer")), Assert.Single(outerActivity.Events).Tags);
        Assert.Empty(parent.Events);
    }

    [Theory]
    [InlineData("sample")]
    [InlineData("start")]
    [InlineData("stop")]
    public void ListenerFailuresCannotReenterOrInterruptDeliveryAndLeaveTheParentActive(string stage)
    {
        using var parent = new Activity("foreign").Start();
        var logger = new Logger();
        var diagnostics = new NavigationDiagnostics { Logger = logger };
        List<NavigationDiagnosticEvent> received = [];
        using var subscription = diagnostics.Subscribe(received.Add);
        int failures = 0;
        void Check(string callback)
        {
            if (stage == callback && failures == 0)
            {
                failures++;
                diagnostics.Write(Event("nested"));
                throw new InvalidOperationException();
            }
        }

        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NavigationDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
            {
                Check("sample");
                return ActivitySamplingResult.AllData;
            },
            ActivityStarted = _ => Check("start"),
            ActivityStopped = _ => Check("stop"),
        };
        ActivitySource.AddActivityListener(listener);

        using (var operation = diagnostics.BeginOperation("op"))
        {
            if (stage != "stop")
                Assert.Same(parent, Activity.Current);
            operation.Write(Event());
        }

        Assert.Equal(1, failures);
        Assert.Same(parent, Activity.Current);
        Assert.False(parent.IsStopped);
        Assert.Empty(parent.Events);
        AssertLog(Assert.Single(received), Assert.Single(logger.Entries));

        using (var next = diagnostics.BeginOperation("next"))
        {
            var activity = Assert.IsType<Activity>(Activity.Current);
            Assert.Same(parent, activity.Parent);
            next.Write(Event("next"));
            Assert.Single(activity.Events);
        }
        Assert.Same(parent, Activity.Current);
    }

    private static ActivityListener Listen(ActivitySamplingResult sampling)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NavigationDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => sampling,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static void AssertLog(NavigationDiagnosticEvent diagnostic, Entry entry)
    {
        Assert.Equal(diagnostic.Severity, entry.Level);
        Assert.Equal((int)diagnostic.Kind, entry.Id.Id);
        Assert.Equal(diagnostic.Kind.ToString(), entry.Id.Name);
        Assert.Null(entry.Exception);
        Assert.Equal(diagnostic.Message, entry.Message);
        AssertFields(diagnostic, LogFields(entry));
    }

    private static IReadOnlyList<KeyValuePair<string, object?>> LogFields(Entry entry) =>
        Assert.IsAssignableFrom<IReadOnlyList<KeyValuePair<string, object?>>>(entry.State);

    private static void AssertFailureFields(IEnumerable<KeyValuePair<string, object?>> values)
    {
        var fields = values.ToDictionary();
        var report = new NavigationDiagnosticEvent(DiagnosticObserverFailed, "op",
            "A diagnostic observer threw an exception.", Assert.IsType<DateTimeOffset>(fields["Timestamp"]),
            LogLevel.Error, new Dictionary<string, object?> { ["originalKind"] = PlanningCompleted });
        AssertFields(report, fields);
    }

    private static void AssertFields(NavigationDiagnosticEvent diagnostic, IEnumerable<KeyValuePair<string, object?>> values)
    {
        var fields = values.ToDictionary();
        Assert.Equal(6 + diagnostic.Data.Count, fields.Count);
        Assert.Equal(diagnostic.OperationId, fields["OperationId"]);
        Assert.Equal(diagnostic.Kind.ToString(), fields["Kind"]);
        Assert.Equal(diagnostic.Phase.ToString(), fields["Phase"]);
        Assert.Equal(diagnostic.Severity.ToString(), fields["Severity"]);
        Assert.Equal(diagnostic.Message, fields["Message"]);
        Assert.True(diagnostic.Timestamp.EqualsExact(Assert.IsType<DateTimeOffset>(fields["Timestamp"])));
        foreach (var entry in diagnostic.Data)
            Assert.Equal(entry.Value, fields["data." + entry.Key]);
    }

    private sealed record Entry(LogLevel Level, EventId Id, object? State, Exception? Exception, string Message);

    private sealed class Logger : ILogger
    {
        public List<LogLevel> Checked { get; } = [];
        public List<Entry> Entries { get; } = [];
        public Func<LogLevel, bool> Enabled { get; set; } = _ => true;
        public Action? OnLog { get; set; }

        public bool IsEnabled(LogLevel logLevel)
        {
            Checked.Add(logLevel);
            return Enabled(logLevel);
        }

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            OnLog?.Invoke();
            Entries.Add(new Entry(level, id, state, exception, formatter(state, exception)));
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    }

    private sealed class InvalidRedactor(bool throws) : INavigationDiagnosticRedactor
    {
        public NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent diagnosticEvent) =>
            throws ? throw new InvalidOperationException("private") : Event("changed");
    }

    private sealed class Redactor : INavigationDiagnosticRedactor
    {
        public List<NavigationDiagnosticEvent> Inputs { get; } = [];

        public NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent diagnosticEvent)
        {
            Inputs.Add(diagnosticEvent);
            return new(diagnosticEvent.Kind, diagnosticEvent.OperationId, diagnosticEvent.Message,
                diagnosticEvent.Timestamp, diagnosticEvent.Severity, new Dictionary<string, object?>
                {
                    [NavigationDiagnosticDataKeys.Reason] = $"changed {Inputs.Count}",
                    [NavigationDiagnosticDataKeys.WindowId] = "private",
                });
        }
    }
}
