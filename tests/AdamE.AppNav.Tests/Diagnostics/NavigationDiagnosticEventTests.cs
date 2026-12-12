using AdamE.AppNav.Diagnostics;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AdamE.AppNav.Tests.Diagnostics;

public sealed class NavigationDiagnosticEventTests
{
    private const string Secret = "secret-7f3a";

    private static readonly DateTimeOffset Noon = new(2026, 1, 2, 12, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public void AnEventKeepsThePartsItIsGiven()
    {
        var data = new Dictionary<string, object?>
        {
            [NavigationDiagnosticDataKeys.RouteType] = "ItemRoute",
            [NavigationDiagnosticDataKeys.DurationMs] = 1.5,
            ["extra"] = null,
        };

        var diagnostic = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.PlanningCompleted, " op 1 ", " Planned. ", Noon, LogLevel.Debug, data);

        Assert.Equal(NavigationDiagnosticEventKind.PlanningCompleted, diagnostic.Kind);
        Assert.Equal(NavigationDiagnosticPhase.Planning, diagnostic.Phase);
        Assert.Equal(" op 1 ", diagnostic.OperationId);
        Assert.Equal(" Planned. ", diagnostic.Message);
        Assert.Equal(Noon, diagnostic.Timestamp);
        Assert.Equal(TimeSpan.FromHours(2), diagnostic.Timestamp.Offset);
        Assert.Equal(LogLevel.Debug, diagnostic.Severity);
        Assert.Equal(3, diagnostic.Data.Count);
        Assert.Equal("ItemRoute", diagnostic.Data[NavigationDiagnosticDataKeys.RouteType]);
        Assert.Equal(1.5, diagnostic.Data[NavigationDiagnosticDataKeys.DurationMs]);
        Assert.True(diagnostic.Data.TryGetValue("extra", out object? extra));
        Assert.Null(extra);
    }

    // An event made without data, or with none, has data that is empty and not null.
    [Fact]
    public void AnEventWithoutDataHasNone()
    {
        var without = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.PresentationFailed, "op", "Failed.", Noon, LogLevel.Error);
        var withNull = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.PresentationFailed, "op", "Failed.", Noon, LogLevel.Error, null);
        var withEmpty = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.PresentationFailed,
            "op",
            "Failed.",
            Noon,
            LogLevel.Error,
            new Dictionary<string, object?>());

        Assert.Empty(without.Data);
        Assert.Empty(withNull.Data);
        Assert.Empty(withEmpty.Data);
        Assert.False(without.Data.ContainsKey("anything"));
    }

    // The data is copied: a change to the dictionary that was given does not change the event, and the data of an
    // event cannot be changed through what it hands out.
    [Fact]
    public void TheDataOfAnEventIsCopiedAndReadOnly()
    {
        var data = new Dictionary<string, object?> { ["one"] = 1 };

        var diagnostic = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.RouteMatched, "op", "Matched.", Noon, LogLevel.Information, data);
        data["one"] = 2;
        data["two"] = 2;

        Assert.Equal(1, diagnostic.Data["one"]);
        Assert.Single(diagnostic.Data);
        Assert.False(diagnostic.Data is IDictionary<string, object?>);
        Assert.False(diagnostic.Data is Dictionary<string, object?>);
    }

    // Names are looked up ordinally and case-sensitively, whatever the dictionary that was given compared them by.
    // Two names that it told apart and that are one name here keep one entry.
    [Fact]
    public void TheNamesOfTheDataAreComparedOrdinally()
    {
        var caseInsensitive = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Name"] = 1 };
        var byReference = new Dictionary<string, object?>(ReferenceEqualityComparer.Instance)
        {
            [new string("same")] = 1,
            [new string("same")] = 2,
        };

        var first = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.RouteMatched, "op", "Matched.", Noon, LogLevel.Information, caseInsensitive);
        var second = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.RouteMatched, "op", "Matched.", Noon, LogLevel.Information, byReference);

        Assert.True(first.Data.ContainsKey("Name"));
        Assert.False(first.Data.ContainsKey("name"));
        Assert.Single(second.Data);
        Assert.Equal(2, second.Data["same"]);
    }

    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        var undefined = (NavigationDiagnosticEventKind)0;
        var blankName = new Dictionary<string, object?> { [" "] = 1 };
        NavigationDiagnosticEventKind kind = NavigationDiagnosticEventKind.RouteMatched;

        ArgumentOutOfRangeException noKind = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationDiagnosticEvent(undefined, null!, null!, Noon, LogLevel.None, blankName));
        Assert.Equal("kind", noKind.ParamName);
        Assert.Equal(undefined, noKind.ActualValue);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationDiagnosticEvent(kind, null!, null!, Noon, LogLevel.None, blankName)).ParamName);
        Assert.Equal(
            "operationId",
            Assert.Throws<ArgumentException>(
                () => new NavigationDiagnosticEvent(kind, " ", null!, Noon, LogLevel.None, blankName)).ParamName);
        Assert.Equal(
            "message",
            Assert.Throws<ArgumentNullException>(
                () => new NavigationDiagnosticEvent(kind, "op", null!, Noon, LogLevel.None, blankName)).ParamName);
        Assert.Equal(
            "message",
            Assert.Throws<ArgumentException>(
                () => new NavigationDiagnosticEvent(kind, "op", "\t", Noon, LogLevel.None, blankName)).ParamName);
        ArgumentOutOfRangeException noSeverity = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationDiagnosticEvent(kind, "op", "Matched.", Noon, LogLevel.None, blankName));
        Assert.Equal("severity", noSeverity.ParamName);
        Assert.Equal(LogLevel.None, noSeverity.ActualValue);
        Assert.Equal(
            "data",
            Assert.Throws<ArgumentException>(
                () => new NavigationDiagnosticEvent(
                    kind, "op", "Matched.", Noon, LogLevel.Warning, blankName)).ParamName);
        Assert.Equal(
            "kind",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new NavigationDiagnosticEvent(undefined, "op", "Matched.", Noon, LogLevel.Warning)).ParamName);
    }

    // A severity is any value of LogLevel but None.
    [Theory]
    [InlineData(LogLevel.Trace, true)]
    [InlineData(LogLevel.Debug, true)]
    [InlineData(LogLevel.Information, true)]
    [InlineData(LogLevel.Warning, true)]
    [InlineData(LogLevel.Error, true)]
    [InlineData(LogLevel.Critical, true)]
    [InlineData(LogLevel.None, false)]
    [InlineData((LogLevel)7, false)]
    [InlineData((LogLevel)(-1), false)]
    public void ASeverityIsAnyLogLevelButNone(LogLevel severity, bool accepted)
    {
        NavigationDiagnosticEvent Make() => new(
            NavigationDiagnosticEventKind.RouteMatched, "op", "Matched.", Noon, severity);

        if (accepted)
            Assert.Equal(severity, Make().Severity);
        else
            Assert.Equal("severity", Assert.Throws<ArgumentOutOfRangeException>(Make).ParamName);
    }

    // A name of the data that is empty or only white space is rejected, also among names that are not.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public void ANameOfTheDataThatIsBlankIsRejected(string name)
    {
        var data = new Dictionary<string, object?> { ["good"] = 1, [name] = 2 };

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationDiagnosticEvent(
                NavigationDiagnosticEventKind.RouteMatched, "op", "Matched.", Noon, LogLevel.Information, data));

        Assert.Equal("data", exception.ParamName);
        Assert.StartsWith(
            "The data has a name that is empty or only white space.", exception.Message, StringComparison.Ordinal);
    }

    // An event is compared by reference, and prints nothing it holds. The messages of the exceptions its
    // constructors raise contain no part of it.
    [Fact]
    public void AnEventIsComparedByReferenceAndPrintsOnlyItsTypeName()
    {
        var data = new Dictionary<string, object?> { [Secret] = Secret };
        var first = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.RouteMatched, Secret, Secret, Noon, LogLevel.Information, data);
        var second = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.RouteMatched, Secret, Secret, Noon, LogLevel.Information, data);
        data[" "] = Secret;

        ArgumentException blank = Assert.Throws<ArgumentException>(
            () => new NavigationDiagnosticEvent(
                NavigationDiagnosticEventKind.RouteMatched, Secret, Secret, Noon, LogLevel.Information, data));
        ArgumentOutOfRangeException severity = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationDiagnosticEvent(
                NavigationDiagnosticEventKind.RouteMatched, Secret, Secret, Noon, LogLevel.None, data));

        Assert.NotEqual(first, second);
        Assert.True(first.Equals(first));
        Assert.Equal("AdamE.AppNav.Diagnostics.NavigationDiagnosticEvent", first.ToString());
        Assert.DoesNotContain(Secret, blank.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, severity.Message, StringComparison.Ordinal);
        Assert.Contains("None", severity.Message, StringComparison.Ordinal);
    }

    // Every kind has its number and belongs to one phase, and an event has the kind it was given.
    [Theory]
    [InlineData(
        NavigationDiagnosticEventKind.RequestTransformStarted, 100, NavigationDiagnosticPhase.RequestTransformation)]
    [InlineData(
        NavigationDiagnosticEventKind.RequestTransformCompleted, 101, NavigationDiagnosticPhase.RequestTransformation)]
    [InlineData(
        NavigationDiagnosticEventKind.RequestTransformFailed, 102, NavigationDiagnosticPhase.RequestTransformation)]
    [InlineData(NavigationDiagnosticEventKind.RouteMatchingStarted, 200, NavigationDiagnosticPhase.RouteMatching)]
    [InlineData(NavigationDiagnosticEventKind.RouteMatched, 201, NavigationDiagnosticPhase.RouteMatching)]
    [InlineData(NavigationDiagnosticEventKind.RouteNotMatched, 202, NavigationDiagnosticPhase.RouteMatching)]
    [InlineData(NavigationDiagnosticEventKind.RouteFallbackSelected, 203, NavigationDiagnosticPhase.RouteMatching)]
    [InlineData(NavigationDiagnosticEventKind.RouteMatchingFailed, 204, NavigationDiagnosticPhase.RouteMatching)]
    [InlineData(NavigationDiagnosticEventKind.RequestPolicyStarted, 300, NavigationDiagnosticPhase.RequestPolicy)]
    [InlineData(NavigationDiagnosticEventKind.RequestPolicyCompleted, 301, NavigationDiagnosticPhase.RequestPolicy)]
    [InlineData(NavigationDiagnosticEventKind.RequestPolicyFailed, 302, NavigationDiagnosticPhase.RequestPolicy)]
    [InlineData(NavigationDiagnosticEventKind.PlanningStarted, 400, NavigationDiagnosticPhase.Planning)]
    [InlineData(NavigationDiagnosticEventKind.PlanningCompleted, 401, NavigationDiagnosticPhase.Planning)]
    [InlineData(NavigationDiagnosticEventKind.PlanningFailed, 402, NavigationDiagnosticPhase.Planning)]
    [InlineData(NavigationDiagnosticEventKind.PresentationStarted, 500, NavigationDiagnosticPhase.Presentation)]
    [InlineData(NavigationDiagnosticEventKind.PresentationCompleted, 501, NavigationDiagnosticPhase.Presentation)]
    [InlineData(NavigationDiagnosticEventKind.PresentationFailed, 502, NavigationDiagnosticPhase.Presentation)]
    [InlineData(NavigationDiagnosticEventKind.OperationStarted, 600, NavigationDiagnosticPhase.Operation)]
    [InlineData(NavigationDiagnosticEventKind.OperationCompleted, 601, NavigationDiagnosticPhase.Operation)]
    [InlineData(NavigationDiagnosticEventKind.OperationFailed, 602, NavigationDiagnosticPhase.Operation)]
    [InlineData(NavigationDiagnosticEventKind.RedirectAccepted, 700, NavigationDiagnosticPhase.Redirect)]
    [InlineData(NavigationDiagnosticEventKind.RedirectLimitExceeded, 701, NavigationDiagnosticPhase.Redirect)]
    [InlineData(NavigationDiagnosticEventKind.RedirectLoopDetected, 702, NavigationDiagnosticPhase.Redirect)]
    [InlineData(NavigationDiagnosticEventKind.ReconciliationStarted, 800, NavigationDiagnosticPhase.Reconciliation)]
    [InlineData(NavigationDiagnosticEventKind.ReconciliationCompleted, 801, NavigationDiagnosticPhase.Reconciliation)]
    [InlineData(NavigationDiagnosticEventKind.ReconciliationFailed, 802, NavigationDiagnosticPhase.Reconciliation)]
    [InlineData(NavigationDiagnosticEventKind.RefreshStarted, 900, NavigationDiagnosticPhase.Refresh)]
    [InlineData(NavigationDiagnosticEventKind.RefreshCompleted, 901, NavigationDiagnosticPhase.Refresh)]
    [InlineData(NavigationDiagnosticEventKind.RefreshFailed, 902, NavigationDiagnosticPhase.Refresh)]
    [InlineData(NavigationDiagnosticEventKind.BackStarted, 1100, NavigationDiagnosticPhase.Back)]
    [InlineData(NavigationDiagnosticEventKind.BackCompleted, 1101, NavigationDiagnosticPhase.Back)]
    [InlineData(NavigationDiagnosticEventKind.BackFailed, 1102, NavigationDiagnosticPhase.Back)]
    [InlineData(NavigationDiagnosticEventKind.BackCanceled, 1103, NavigationDiagnosticPhase.Back)]
    [InlineData(NavigationDiagnosticEventKind.BackUnhandled, 1104, NavigationDiagnosticPhase.Back)]
    [InlineData(NavigationDiagnosticEventKind.BackPolicyStarted, 1200, NavigationDiagnosticPhase.BackPolicy)]
    [InlineData(NavigationDiagnosticEventKind.BackPolicyCompleted, 1201, NavigationDiagnosticPhase.BackPolicy)]
    [InlineData(NavigationDiagnosticEventKind.BackPolicyFailed, 1202, NavigationDiagnosticPhase.BackPolicy)]
    [InlineData(NavigationDiagnosticEventKind.DiagnosticObserverFailed, 1000, NavigationDiagnosticPhase.Diagnostics)]
    public void EveryKindHasItsNumberAndItsPhase(
        NavigationDiagnosticEventKind kind, int number, NavigationDiagnosticPhase phase)
    {
        var diagnostic = new NavigationDiagnosticEvent(kind, "op", "Happened.", Noon, LogLevel.Information);

        Assert.Equal(number, (int)kind);
        Assert.Equal(kind, diagnostic.Kind);
        Assert.Equal(phase, diagnostic.Phase);
    }

    // The theory above has every kind: a kind that is added without a phase makes no event here, and one that is
    // added without a row there changes the count.
    [Fact]
    public void EveryKindThatIsDefinedMakesAnEvent()
    {
        NavigationDiagnosticEventKind[] kinds = Enum.GetValues<NavigationDiagnosticEventKind>();

        Assert.Equal(38, kinds.Length);
        Assert.All(
            kinds,
            kind => Assert.Equal(
                kind, new NavigationDiagnosticEvent(kind, "op", "Happened.", Noon, LogLevel.Trace).Kind));
    }

    // A number that is not a kind makes no event: zero, which no kind has, a number in a gap between kinds, a
    // negative one and a large one.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(103)]
    [InlineData(603)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void ANumberThatIsNotAKindMakesNoEvent(int number)
    {
        var kind = (NavigationDiagnosticEventKind)number;

        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationDiagnosticEvent(kind, "op", "Happened.", Noon, LogLevel.Trace));

        Assert.Equal("kind", exception.ParamName);
        Assert.Equal(kind, exception.ActualValue);
        Assert.False(Enum.IsDefined(kind));
    }

    // No phase has the number 0, and the numbers of the phases are fixed.
    [Theory]
    [InlineData(NavigationDiagnosticPhase.RequestTransformation, 1)]
    [InlineData(NavigationDiagnosticPhase.RouteMatching, 2)]
    [InlineData(NavigationDiagnosticPhase.RequestPolicy, 3)]
    [InlineData(NavigationDiagnosticPhase.Planning, 4)]
    [InlineData(NavigationDiagnosticPhase.Presentation, 5)]
    [InlineData(NavigationDiagnosticPhase.Operation, 6)]
    [InlineData(NavigationDiagnosticPhase.Redirect, 7)]
    [InlineData(NavigationDiagnosticPhase.Reconciliation, 8)]
    [InlineData(NavigationDiagnosticPhase.Refresh, 9)]
    [InlineData(NavigationDiagnosticPhase.Diagnostics, 10)]
    [InlineData(NavigationDiagnosticPhase.Back, 11)]
    [InlineData(NavigationDiagnosticPhase.BackPolicy, 12)]
    public void TheNumbersOfThePhasesAreFixed(NavigationDiagnosticPhase phase, int number)
    {
        Assert.Equal(number, (int)phase);
        Assert.False(Enum.IsDefined((NavigationDiagnosticPhase)0));
    }

    [Fact]
    public void ThereAreTwelvePhases()
    {
        Assert.Equal(12, Enum.GetValues<NavigationDiagnosticPhase>().Length);
    }

    // The names of the data keys are fixed, and no two keys have the same name.
    [Fact]
    public void TheNamesOfTheDataKeysAreFixed()
    {
        string[] names =
        [
            NavigationDiagnosticDataKeys.DurationMs,
            NavigationDiagnosticDataKeys.ExceptionType,
            NavigationDiagnosticDataKeys.ExceptionMessage,
            NavigationDiagnosticDataKeys.Reason,
            NavigationDiagnosticDataKeys.Uri,
            NavigationDiagnosticDataKeys.RequestSource,
            NavigationDiagnosticDataKeys.ReconciliationSource,
            NavigationDiagnosticDataKeys.RequestDisposition,
            NavigationDiagnosticDataKeys.WindowId,
            NavigationDiagnosticDataKeys.RouteType,
            NavigationDiagnosticDataKeys.RouteTemplate,
            NavigationDiagnosticDataKeys.RouteDiagnosticCode,
            NavigationDiagnosticDataKeys.PlanKind,
            NavigationDiagnosticDataKeys.ContextualFallback,
            NavigationDiagnosticDataKeys.PolicyType,
            NavigationDiagnosticDataKeys.RequestTransformerType,
            NavigationDiagnosticDataKeys.OriginalKind,
        ];

        Assert.Equal(
            [
                "durationMs", "exceptionType", "exceptionMessage", "reason", "uri", "requestSource", "reconciliationSource",
                "requestDisposition", "windowId", "routeType", "routeTemplate", "routeDiagnosticCode", "planKind",
                "contextualFallback", "policyType", "requestTransformerType", "originalKind",
            ],
            names);
        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            names.Length,
            typeof(NavigationDiagnosticDataKeys).GetFields().Count(field => field.IsLiteral));
    }
}
