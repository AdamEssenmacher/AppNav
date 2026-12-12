using System.Reflection;
using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AdamE.AppNav.Tests.Diagnostics;

public sealed class NavigationDiagnosticRedactorsTests
{
    private const string Secret = "secret-7f3a";

    private static readonly DateTimeOffset Noon = new(2026, 1, 2, 12, 0, 0, TimeSpan.FromHours(2));

    private static readonly INavigationDiagnosticRedactor Safe = NavigationDiagnosticRedactors.Safe;

    // Every name the safe redactor keeps, with a value of the type that name stands for.
    public static TheoryData<string, object> KeptEntries => new()
    {
        { NavigationDiagnosticDataKeys.DurationMs, 1.5 },
        { NavigationDiagnosticDataKeys.ExceptionType, "System.InvalidOperationException" },
        { NavigationDiagnosticDataKeys.Reason, "Canonical state" },
        { NavigationDiagnosticDataKeys.RequestSource, NavigationRequestSource.AppLink },
        { NavigationDiagnosticDataKeys.ReconciliationSource, NavigationReconciliationSource.HostBack },
        { NavigationDiagnosticDataKeys.RequestDisposition, RouterNavigationDisposition.Canonical },
        { NavigationDiagnosticDataKeys.RouteType, "MyApp.Routes.ItemRoute" },
        { NavigationDiagnosticDataKeys.RouteTemplate, "/items/{id}" },
        { NavigationDiagnosticDataKeys.RouteDiagnosticCode, "APPNAV001" },
        { NavigationDiagnosticDataKeys.PlanKind, NavigationPlanKind.Navigate },
        { NavigationDiagnosticDataKeys.ContextualFallback, true },
        { NavigationDiagnosticDataKeys.PolicyType, "MyApp.SignInPolicy" },
        { NavigationDiagnosticDataKeys.RequestTransformerType, "MyApp.LegacyLinks" },
        { NavigationDiagnosticDataKeys.OriginalKind, NavigationDiagnosticEventKind.PlanningFailed },
    };

    [Fact]
    public void TheSafeRedactorIsOneRedactor()
    {
        Assert.NotNull(Safe);
        Assert.Same(Safe, NavigationDiagnosticRedactors.Safe);
    }

    [Theory]
    [MemberData(nameof(KeptEntries))]
    public void ANameThatIsListedIsKeptWithAValueOfItsType(string name, object value)
    {
        NavigationDiagnosticEvent diagnostic = Event(new() { [name] = value });

        NavigationDiagnosticEvent safe = Safe.Redact(diagnostic);

        Assert.Same(diagnostic, safe);
        Assert.Equal(value, safe.Data[name]);
    }

    // A value that is not of the type its name stands for is one the redactor cannot answer for.
    [Theory]
    [MemberData(nameof(KeptEntries))]
    public void ANameThatIsListedIsLeftOutWithAValueOfAnotherType(string name, object value)
    {
        object other = value is string ? 7 : Secret;

        Assert.Empty(Safe.Redact(Event(new() { [name] = other })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [name] = new Uri("https://example.com/" + Secret) })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [name] = null })).Data);
    }

    [Theory]
    [InlineData(NavigationDiagnosticDataKeys.DurationMs, 2)]
    [InlineData(NavigationDiagnosticDataKeys.DurationMs, 2L)]
    [InlineData(NavigationDiagnosticDataKeys.DurationMs, 2f)]
    [InlineData(NavigationDiagnosticDataKeys.ContextualFallback, "true")]
    [InlineData(NavigationDiagnosticDataKeys.RequestSource, 2)]
    [InlineData(NavigationDiagnosticDataKeys.ReconciliationSource, NavigationRequestSource.HostBack)]
    [InlineData(NavigationDiagnosticDataKeys.RequestSource, RouterNavigationDisposition.Canonical)]
    [InlineData(NavigationDiagnosticDataKeys.RequestDisposition, NavigationRequestSource.AppLink)]
    [InlineData(NavigationDiagnosticDataKeys.PlanKind, "Navigate")]
    [InlineData(NavigationDiagnosticDataKeys.PlanKind, NavigationRequestSource.AppLink)]
    [InlineData(NavigationDiagnosticDataKeys.OriginalKind, NavigationPlanKind.Navigate)]
    public void AValueOfATypeThatIsOnlyLikeTheListedOneIsLeftOut(string name, object value)
    {
        Assert.Empty(Safe.Redact(Event(new() { [name] = value })).Data);
    }

    [Theory]
    [InlineData(NavigationDiagnosticDataKeys.ExceptionMessage)]
    [InlineData(NavigationDiagnosticDataKeys.WindowId)]
    [InlineData("userName")]
    [InlineData("RouteType")]
    [InlineData("routetype")]
    [InlineData(" routeType")]
    public void ANameThatIsNotListedIsLeftOut(string name)
    {
        Assert.Empty(Safe.Redact(Event(new() { [name] = Secret })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [name] = true })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [name] = 1.5 })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [name] = NavigationPlanKind.Navigate })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [name] = null })).Data);
    }

    // Every name of NavigationDiagnosticDataKeys is one the redactor keeps or leaves out by a decision
    // that is written down here: a name that is added fails this test until it is given its place.
    [Fact]
    public void EveryNameOfTheDataKeysHasItsPlace()
    {
        string[] names = [.. typeof(NavigationDiagnosticDataKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (string)field.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal)];

        string[] placed =
        [
            .. KeptEntries.Select(row => (string)row.Data.Item1),
            NavigationDiagnosticDataKeys.Uri,
            NavigationDiagnosticDataKeys.ExceptionMessage,
            NavigationDiagnosticDataKeys.WindowId,
        ];

        Assert.Equal(names, placed.Order(StringComparer.Ordinal));
    }

    // Nothing of a URI is kept, not its scheme either: a scheme can be a text the user chose, as in the last ones.
    [Theory]
    [InlineData("https://example.com/orders/42?token=secret-7f3a#top")]
    [InlineData("myapp://secret-7f3a/profile")]
    [InlineData("/orders/secret-7f3a")]
    [InlineData("https:")]
    [InlineData("secret-7f3a:x")]
    [InlineData("jane.doe:profile")]
    [InlineData("")]
    public void AUriIsLeftOutWhateverItIs(string uri)
    {
        Assert.Empty(Safe.Redact(Event(new() { [NavigationDiagnosticDataKeys.Uri] = uri })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [NavigationDiagnosticDataKeys.Uri] = null })).Data);
        Assert.Empty(Safe.Redact(Event(new() { [NavigationDiagnosticDataKeys.Uri] = 7 })).Data);
        Assert.Empty(Safe.Redact(Event(new()
        {
            [NavigationDiagnosticDataKeys.Uri] = new Uri(uri, UriKind.RelativeOrAbsolute),
        })).Data);
    }

    // A number of the type of an enum that the enum does not define is not one of its values.
    [Fact]
    public void ANumberThatAnEnumDoesNotDefineIsLeftOut()
    {
        NavigationDiagnosticEvent safe = Safe.Redact(Event(new()
        {
            [NavigationDiagnosticDataKeys.RequestSource] = (NavigationRequestSource)999,
            [NavigationDiagnosticDataKeys.ReconciliationSource] = (NavigationReconciliationSource)999,
            [NavigationDiagnosticDataKeys.RequestDisposition] = (RouterNavigationDisposition)999,
            [NavigationDiagnosticDataKeys.PlanKind] = (NavigationPlanKind)999,
            [NavigationDiagnosticDataKeys.OriginalKind] = (NavigationDiagnosticEventKind)0,
        }));

        Assert.Empty(safe.Data);
    }

    // The redactor checks that a number is a double and a text a string, and not which number or text it is.
    [Theory]
    [InlineData(NavigationDiagnosticDataKeys.DurationMs, double.NaN)]
    [InlineData(NavigationDiagnosticDataKeys.DurationMs, double.NegativeInfinity)]
    [InlineData(NavigationDiagnosticDataKeys.DurationMs, -1.0)]
    [InlineData(NavigationDiagnosticDataKeys.Reason, "")]
    [InlineData(NavigationDiagnosticDataKeys.Reason, "Opened for secret-7f3a")]
    [InlineData(NavigationDiagnosticDataKeys.RouteTemplate, " ")]
    public void ANumberOrATextUnderAListedNameIsKeptWhateverItIs(string name, object value)
    {
        NavigationDiagnosticEvent diagnostic = Event(new() { [name] = value });

        Assert.Same(diagnostic, Safe.Redact(diagnostic));
    }

    [Fact]
    public void TheEventThatIsReturnedHasTheSamePartsAndTheDataThatIsLeft()
    {
        var diagnostic = new NavigationDiagnosticEvent(
            NavigationDiagnosticEventKind.RouteMatchingFailed,
            " op 1 ",
            " Matching failed. ",
            Noon,
            LogLevel.Error,
            new Dictionary<string, object?>
            {
                [NavigationDiagnosticDataKeys.Uri] = "https://example.com/items/" + Secret,
                [NavigationDiagnosticDataKeys.ExceptionType] = "System.FormatException",
                [NavigationDiagnosticDataKeys.ExceptionMessage] = "No item " + Secret,
                [NavigationDiagnosticDataKeys.WindowId] = Secret,
                [NavigationDiagnosticDataKeys.DurationMs] = 0.25,
                ["custom"] = Secret,
            });

        NavigationDiagnosticEvent safe = Safe.Redact(diagnostic);

        Assert.NotSame(diagnostic, safe);
        Assert.Equal(NavigationDiagnosticEventKind.RouteMatchingFailed, safe.Kind);
        Assert.Equal(NavigationDiagnosticPhase.RouteMatching, safe.Phase);
        Assert.Equal(" op 1 ", safe.OperationId);
        Assert.Equal(" Matching failed. ", safe.Message);
        Assert.Equal(Noon, safe.Timestamp);
        Assert.Equal(TimeSpan.FromHours(2), safe.Timestamp.Offset);
        Assert.Equal(LogLevel.Error, safe.Severity);
        Assert.Equal(2, safe.Data.Count);
        Assert.Equal("System.FormatException", safe.Data[NavigationDiagnosticDataKeys.ExceptionType]);
        Assert.Equal(0.25, safe.Data[NavigationDiagnosticDataKeys.DurationMs]);
        Assert.DoesNotContain(safe.Data.Values, value => value is string text && text.Contains(Secret));

        // The event that was given is as it was.
        Assert.Equal(6, diagnostic.Data.Count);
        Assert.Equal(Secret, diagnostic.Data["custom"]);
    }

    [Fact]
    public void AnEventWithNothingToLeaveOutIsReturnedItself()
    {
        NavigationDiagnosticEvent without = Event(null);
        NavigationDiagnosticEvent withSafeData = Event(new()
        {
            [NavigationDiagnosticDataKeys.DurationMs] = 0.0,
            [NavigationDiagnosticDataKeys.RouteType] = "MyApp.Routes.ItemRoute",
            [NavigationDiagnosticDataKeys.ContextualFallback] = false,
        });

        Assert.Same(without, Safe.Redact(without));
        Assert.Same(withSafeData, Safe.Redact(withSafeData));
    }

    // What the redactor gives is what it gives again: an event that it made has nothing more to leave out.
    [Fact]
    public void AnEventTheRedactorMadeIsReturnedItself()
    {
        NavigationDiagnosticEvent once = Safe.Redact(Event(new()
        {
            [NavigationDiagnosticDataKeys.Uri] = "MyApp://items/" + Secret,
            [NavigationDiagnosticDataKeys.PlanKind] = NavigationPlanKind.Back,
        }));

        Assert.Single(once.Data);
        Assert.Same(once, Safe.Redact(once));
    }

    [Fact]
    public void AnEventWhoseWholeDataIsLeftOutHasNone()
    {
        NavigationDiagnosticEvent safe = Safe.Redact(Event(new()
        {
            [NavigationDiagnosticDataKeys.ExceptionMessage] = Secret,
            ["custom"] = 1,
        }));

        Assert.Empty(safe.Data);
        Assert.False(safe.Data.ContainsKey("custom"));
    }

    [Fact]
    public void AnEventThatIsNullIsRejected()
    {
        var exception = Assert.Throws<ArgumentNullException>(() => Safe.Redact(null!));

        Assert.Equal("diagnosticEvent", exception.ParamName);
    }

    [Fact]
    public void TheNumbersOfTheDataModesAreFixedAndSafeIsTheModeThatWasNeverSet()
    {
        Assert.Equal(0, (int)NavigationDiagnosticDataMode.Safe);
        Assert.Equal(1, (int)NavigationDiagnosticDataMode.Full);
        Assert.Equal(NavigationDiagnosticDataMode.Safe, default(NavigationDiagnosticDataMode));
        Assert.Equal(2, Enum.GetValues<NavigationDiagnosticDataMode>().Length);
    }

    private static NavigationDiagnosticEvent Event(Dictionary<string, object?>? data) =>
        new(NavigationDiagnosticEventKind.PlanningCompleted, "op", "Planned.", Noon, LogLevel.Debug, data);
}
