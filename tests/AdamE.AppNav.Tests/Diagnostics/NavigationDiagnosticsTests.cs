using AdamE.AppNav.Diagnostics;
using Microsoft.Extensions.Logging;
using Xunit;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticDataKeys;
using static AdamE.AppNav.Diagnostics.NavigationDiagnosticEventKind;

namespace AdamE.AppNav.Tests.Diagnostics;

public sealed class NavigationDiagnosticsTests
{
    private static readonly NavigationDiagnosticEvent Original = new(
        PlanningCompleted, " op ", "Planned.", DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(2)),
        LogLevel.Debug, new Dictionary<string, object?> { [Reason] = "Plan", [WindowId] = "private" });

    [Fact]
    public void InvalidArgumentsAreRejectedEvenWithoutSubscribers()
    {
        var diagnostics = new NavigationDiagnostics();
        Action<NavigationDiagnosticEvent> observer = _ => { };

        Assert.Throws<ArgumentOutOfRangeException>("dataMode",
            () => new NavigationDiagnostics((NavigationDiagnosticDataMode)99));
        Assert.Throws<ArgumentNullException>("observer", () => diagnostics.Subscribe(null!));
        Assert.Throws<ArgumentException>("observer", () => diagnostics.Subscribe(observer + observer));
        Assert.Throws<ArgumentNullException>("diagnosticEvent", () => diagnostics.Write(null!));
    }

    [Fact]
    public void EachSubscriptionHasItsOwnPlaceAndLifetime()
    {
        var diagnostics = new NavigationDiagnostics();
        List<string> calls = [];
        void Observe(NavigationDiagnosticEvent _) => calls.Add("duplicate");

        using var first = diagnostics.Subscribe(Observe);
        using var middle = diagnostics.Subscribe(_ => calls.Add("middle"));
        using var last = diagnostics.Subscribe(Observe);
        diagnostics.Write(Original);
        first.Dispose();
        first.Dispose();
        diagnostics.Write(Original);
        last.Dispose();
        diagnostics.Write(Original);

        Assert.Equal(["duplicate", "middle", "duplicate", "middle", "duplicate", "middle"], calls);
    }

    [Fact]
    public void RedactionRunsOnceForTheSnapshotTakenBeforeItStarts()
    {
        List<string> calls = [];
        IDisposable? removed = null;
        IDisposable? added = null;
        NavigationDiagnostics? diagnostics = null;
        diagnostics = new NavigationDiagnostics(redactor: new Redactor(ChangeSubscriptions));

        NavigationDiagnosticEvent ChangeSubscriptions(NavigationDiagnosticEvent diagnostic)
        {
            calls.Add("redact");
            removed?.Dispose();
            added ??= diagnostics!.Subscribe(_ => calls.Add("added"));
            return diagnostic;
        }

        diagnostics.Write(Original);
        using var first = diagnostics.Subscribe(_ => calls.Add("first"));
        removed = diagnostics.Subscribe(_ => calls.Add("removed"));
        diagnostics.Write(Original);
        diagnostics.Write(Original);
        added?.Dispose();

        Assert.Equal(["redact", "first", "removed", "redact", "first", "added"], calls);
    }

    [Theory]
    [InlineData(NavigationDiagnosticDataMode.Safe)]
    [InlineData(NavigationDiagnosticDataMode.Full)]
    public void SafeModeFiltersBothWhatTheRedactorSeesAndWhatItReturns(NavigationDiagnosticDataMode mode)
    {
        List<NavigationDiagnosticEvent> inputs = [];
        List<NavigationDiagnosticEvent> outputs = [];
        var redactor = new Redactor(e =>
        {
            inputs.Add(e);
            return new(e.Kind, e.OperationId, e.Message, e.Timestamp, e.Severity,
                new Dictionary<string, object?> { [Reason] = "Changed", [WindowId] = "added" });
        });
        var diagnostics = mode == NavigationDiagnosticDataMode.Safe
            ? new NavigationDiagnostics(redactor: redactor)
            : new NavigationDiagnostics(mode, redactor);
        using var subscription = diagnostics.Subscribe(outputs.Add);
        using var duplicate = diagnostics.Subscribe(outputs.Add);

        diagnostics.Write(Original);

        Assert.Equal(mode, diagnostics.DataMode);
        var input = Assert.Single(inputs);
        Assert.Equal(2, outputs.Count);
        var output = outputs[0];
        Assert.Same(output, outputs[1]);
        Assert.Equal("Plan", input.Data[Reason]);
        Assert.Equal("Changed", output.Data[Reason]);
        if (mode == NavigationDiagnosticDataMode.Safe)
        {
            Assert.Single(input.Data);
            Assert.Single(output.Data);
        }
        else
        {
            Assert.Equal("private", input.Data[WindowId]);
            Assert.Equal("added", output.Data[WindowId]);
        }
    }

    [Theory]
    [InlineData("throw")]
    [InlineData("null")]
    [InlineData("kind")]
    [InlineData("operation")]
    [InlineData("message")]
    [InlineData("time")]
    [InlineData("offset")]
    [InlineData("severity")]
    public void AnInvalidRedactionLeavesOnlyTheOriginalHeaders(string fault)
    {
        var redactor = new Redactor(e => fault switch
        {
            "throw" => throw new InvalidOperationException("private"),
            "null" => null!,
            _ => new(
                fault == "kind" ? PlanningFailed : e.Kind,
                fault == "operation" ? e.OperationId.Trim() : e.OperationId,
                fault == "message" ? "Changed" : e.Message,
                fault == "time" ? e.Timestamp.AddTicks(1) :
                    fault == "offset" ? e.Timestamp.ToUniversalTime() : e.Timestamp,
                fault == "severity" ? LogLevel.Error : e.Severity,
                e.Data),
        });

        foreach (var mode in Enum.GetValues<NavigationDiagnosticDataMode>())
        {
            var diagnostics = new NavigationDiagnostics(mode, redactor);
            List<NavigationDiagnosticEvent> received = [];
            using var subscription = diagnostics.Subscribe(received.Add);
            diagnostics.Write(Original);

            var written = Assert.Single(received);
            Assert.Equal(Original.Kind, written.Kind);
            Assert.Equal(Original.OperationId, written.OperationId);
            Assert.Equal(Original.Message, written.Message);
            Assert.True(Original.Timestamp.EqualsExact(written.Timestamp));
            Assert.Equal(Original.Severity, written.Severity);
            Assert.Empty(written.Data);
        }
    }

    [Theory]
    [InlineData(NavigationDiagnosticDataMode.Safe)]
    [InlineData(NavigationDiagnosticDataMode.Full)]
    public void EachFailureGoesToTheSuccessfulRegistrationsAfterTheOriginalDelivery(NavigationDiagnosticDataMode mode)
    {
        var diagnostics = new NavigationDiagnostics(mode);
        List<NavigationDiagnosticEvent> received = [];
        List<string> calls = [];
        void Throw(NavigationDiagnosticEvent e)
        {
            calls.Add("throw");
            throw new InvalidOperationException("private");
        }

        using var first = diagnostics.Subscribe(e =>
        {
            calls.Add("first");
            if (e.Kind == DiagnosticObserverFailed)
                throw new InvalidOperationException();
        });
        using var second = diagnostics.Subscribe(Throw);
        using var third = diagnostics.Subscribe(Throw);
        using var last = diagnostics.Subscribe(e =>
        {
            calls.Add("last");
            received.Add(e);
            first.Dispose();
        });

        var before = DateTimeOffset.UtcNow;
        diagnostics.Write(Original);
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(["first", "throw", "throw", "last", "first", "last", "first", "last"], calls);
        Assert.Equal(3, received.Count);
        Assert.Equal(Original.Kind, received[0].Kind);
        Assert.Equal(mode == NavigationDiagnosticDataMode.Full, received[0].Data.ContainsKey(WindowId));
        Assert.All(received.Skip(1), failure =>
        {
            Assert.Equal(DiagnosticObserverFailed, failure.Kind);
            Assert.Equal(Original.OperationId, failure.OperationId);
            Assert.Equal("A diagnostic observer threw an exception.", failure.Message);
            Assert.Equal(LogLevel.Error, failure.Severity);
            Assert.Equal(TimeSpan.Zero, failure.Timestamp.Offset);
            Assert.InRange(failure.Timestamp, before, after);
            Assert.Single(failure.Data);
            Assert.Equal(Original.Kind, Assert.IsType<NavigationDiagnosticEventKind>(failure.Data[OriginalKind]));
        });
    }

    [Fact]
    public void WhenEveryObserverThrowsThereIsNobodyToNotifyAndTheNextWriteStillWorks()
    {
        List<NavigationDiagnosticEvent> redacted = [];
        var diagnostics = new NavigationDiagnostics(redactor: new Redactor(e =>
        {
            redacted.Add(e);
            return e;
        }));
        using var throwing = diagnostics.Subscribe(_ => throw new InvalidOperationException());

        diagnostics.Write(Original);
        throwing.Dispose();
        using var next = diagnostics.Subscribe(_ => { });
        diagnostics.Write(Original);

        Assert.Equal([Original.Kind, Original.Kind], redacted.Select(e => e.Kind));
    }

    [Fact]
    public void FailureReportsAreRedactedAndNeverGenerateFurtherReports()
    {
        List<NavigationDiagnosticEvent> received = [];
        var diagnostics = new NavigationDiagnostics(redactor: new Redactor(e =>
            e.Kind == DiagnosticObserverFailed
                ? new(e.Kind, e.OperationId, e.Message, e.Timestamp, e.Severity,
                    new Dictionary<string, object?> { [Reason] = "Changed", [WindowId] = "private" })
                : e));
        using var throwing = diagnostics.Subscribe(_ => throw new InvalidOperationException());
        using var observing = diagnostics.Subscribe(received.Add);

        diagnostics.Write(Original);
        var failure = received[1];
        Assert.Equal(DiagnosticObserverFailed, failure.Kind);
        Assert.Single(failure.Data);
        Assert.Equal("Changed", failure.Data[Reason]);
        diagnostics.Write(failure);

        Assert.Equal([Original.Kind, DiagnosticObserverFailed, DiagnosticObserverFailed], received.Select(e => e.Kind));
    }

    [Fact]
    public void OnlySynchronousReentryOnTheSameInstanceIsSuppressed()
    {
        var other = new NavigationDiagnostics();
        int redactions = 0;
        int deliveries = 0;
        int forwarded = 0;
        NavigationDiagnostics? diagnostics = null;
        diagnostics = new NavigationDiagnostics(redactor: new Redactor(Redact));

        NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent e)
        {
            if (++redactions == 1)
                diagnostics!.Write(e);
            return e;
        }

        using var first = diagnostics.Subscribe(e =>
        {
            if (++deliveries == 1)
                other.Write(e);
        });
        using var second = other.Subscribe(e =>
        {
            forwarded++;
            diagnostics.Write(e);
        });

        diagnostics.Write(Original);
        diagnostics.Write(Original);

        Assert.Equal(2, redactions);
        Assert.Equal(2, deliveries);
        Assert.Equal(1, forwarded);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherThreadCanSubscribeAndWriteDuringACallback(bool duringRedaction)
    {
        var token = TestContext.Current.CancellationToken;
        using var resume = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void PauseOnce()
        {
            if (started.TrySetResult())
                resume.Wait(token);
        }

        var diagnostics = new NavigationDiagnostics(redactor: new Redactor(e =>
        {
            if (duringRedaction)
                PauseOnce();
            return e;
        }));
        using var subscription = diagnostics.Subscribe(_ =>
        {
            if (!duringRedaction)
                PauseOnce();
        });

        var first = Task.Run(() => diagnostics.Write(Original), token);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            await Task.Run(() =>
            {
                List<NavigationDiagnosticEvent> received = [];
                using var added = diagnostics.Subscribe(received.Add);
                diagnostics.Write(Original);
                Assert.Single(received);
            }, token).WaitAsync(TimeSpan.FromSeconds(10), token);
        }
        finally
        {
            resume.Set();
            await first;
        }
    }

    private sealed class Redactor(Func<NavigationDiagnosticEvent, NavigationDiagnosticEvent> redact)
        : INavigationDiagnosticRedactor
    {
        public NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent diagnosticEvent) => redact(diagnosticEvent);
    }
}
