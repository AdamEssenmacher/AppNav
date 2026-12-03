# Diagnostics

Diagnostics report what happens while an operation is carried out, as a series of events that tests, logs and tracing can read. [The path of one navigation](architecture.md#the-path-of-one-navigation) says where they come from. This page describes [the event](#the-event), its [kinds and phases](#kinds-and-phases), and the names of its [data](#data). The types are in the `AdamE.AppNav.Diagnostics` namespace.

The library is not finished here. Nothing in the library writes events yet: the router, which does, is not built. Leaving values out of an event before it is written anywhere, the object events are written to with its observers, and writing events to a log and to a trace are not built yet either.

## The event

A `NavigationDiagnosticEvent` is one thing that happened. It says what happened with its kind, which operation it belongs to with its operation id, and how much it matters with its severity.

```csharp
using AdamE.AppNav.Diagnostics;
using Microsoft.Extensions.Logging;

var planned = new NavigationDiagnosticEvent(
    NavigationDiagnosticEventKind.PlanningCompleted,
    operationId: "operation-1",
    message: "The planner returned a plan.",
    timestamp: new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero),
    severity: LogLevel.Debug,
    data: new Dictionary<string, object?>
    {
        [NavigationDiagnosticDataKeys.RouteType] = "MyApp.Routes.ItemRoute",
        [NavigationDiagnosticDataKeys.ContextualFallback] = false,
    });

Console.WriteLine(planned.Kind);                                              // PlanningCompleted
Console.WriteLine(planned.Phase);                                             // Planning
Console.WriteLine(planned.Severity);                                          // Debug
Console.WriteLine(planned.Data[NavigationDiagnosticDataKeys.RouteType]);      // MyApp.Routes.ItemRoute
Console.WriteLine(planned.Data.ContainsKey(NavigationDiagnosticDataKeys.Uri));   // False
Console.WriteLine(planned);          // AdamE.AppNav.Diagnostics.NavigationDiagnosticEvent
```

| Part | What it says |
| --- | --- |
| `Kind` | what the event reports |
| `Phase` | the part of the work of navigation the event belongs to, which follows from its kind |
| `OperationId` | the id of the operation the event belongs to. The code that writes events gives the events of one operation the same id |
| `Message` | a text for a person to read that says what happened, in fixed words |
| `Timestamp` | when it happened |
| `Severity` | how much the event matters, as a `LogLevel` |
| `Data` | what varies, each value under a name |

- **An event only reports.** The result or the exception of an operation is what counts, and nothing that is done with an event changes it.
- **The message is fixed words, and what varies is in the data.** A message must not contain a value of a route, of metadata or of a link: those belong in the data, each under a name, so that what is written of an event can leave a value out without changing its words. The example's message is the same for every plan, and the type of the route is in its data.
- **The phase is not given with an event.** It is read from the kind, so an event cannot have a phase that its kind does not belong to.
- **The severity is any value of `LogLevel` but `None`,** which is not a severity but the word for writing nothing.
- **The data is copied when the event is made,** so a later change to the dictionary that was given does not change the event. Its names are looked up ordinally and case-sensitively, whatever the dictionary that was given compared them by, and the order in which its entries are enumerated is not defined. A value can be `null`. An event with no data has data that is empty, and never `null`.
- `new NavigationDiagnosticEvent(kind, operationId, message, timestamp, severity)` has no data, and `new NavigationDiagnosticEvent(kind, operationId, message, timestamp, severity, data)` gives every part; the data can be `null`.
- **The arguments are checked in the order they are given.** A kind that is not a value of `NavigationDiagnosticEventKind` throws `ArgumentOutOfRangeException` whose `ParamName` is `kind`. An operation id or a message that is `null` throws `ArgumentNullException`, and one that is empty or only white space throws `ArgumentException`; both are otherwise kept exactly as given. A severity that is not a value of `LogLevel`, or is `None`, throws `ArgumentOutOfRangeException` whose `ParamName` is `severity`. Data with a name that is empty or only white space throws `ArgumentException` whose `ParamName` is `data`.
- An event is compared by reference: two events made from the same parts are different events. Its `ToString` prints only its full type name. The messages of the exceptions its constructors raise contain no operation id, no message and nothing of the data; the one for a kind or a severity that is not one gives the number that was passed.
- An event is a class, not a record, so there is no `with` expression to copy it. Its parts and its data cannot be changed; only an object that is a value of its data can change, where that object can. An event is safe to share across threads to the same extent.

## Kinds and phases

A `NavigationDiagnosticEventKind` says what an event reports, and belongs to one `NavigationDiagnosticPhase`. These are the kinds for the steps of a navigation that the library has so far. The kinds for an operation as a whole, for a redirect, a Back, a reconciliation, a refresh and deferred navigation come with the code that reports them.

| Kind | Number | Phase | The event reports that |
| --- | --- | --- | --- |
| `RequestTransformStarted` | 100 | `RequestTransformation` | a request transformer is about to be given a request |
| `RequestTransformCompleted` | 101 | `RequestTransformation` | a request transformer returned a request that a transformer may return |
| `RequestTransformFailed` | 102 | `RequestTransformation` | a request transformer failed: it threw, as it does for a cancellation, or returned what a transformer must not return |
| `RouteMatchingStarted` | 200 | `RouteMatching` | the URI of a request is about to be matched against the route table. A request that was made for a route is not matched, and has no event of this phase |
| `RouteMatched` | 201 | `RouteMatching` | the URI of a request matched a route |
| `RouteNotMatched` | 202 | `RouteMatching` | the URI of a request matched no route, and there is no fallback route |
| `RouteFallbackSelected` | 203 | `RouteMatching` | the URI of a request matched no route, and the fallback route was taken for it |
| `RouteMatchingFailed` | 204 | `RouteMatching` | matching failed for another reason than that no route matched, as for a value that is not valid |
| `RequestPolicyStarted` | 300 | `RequestPolicy` | a request policy is about to be given a request |
| `RequestPolicyCompleted` | 301 | `RequestPolicy` | a request policy returned a request that a policy may return |
| `RequestPolicyFailed` | 302 | `RequestPolicy` | a request policy failed: it threw, as it does to refuse a request and for a cancellation, or returned what a policy must not return |
| `PlanningStarted` | 400 | `Planning` | the planner is about to be asked for a plan |
| `PlanningCompleted` | 401 | `Planning` | the planner returned a plan that a planner may return |
| `PlanningFailed` | 402 | `Planning` | the planner failed: it threw, as it does for a cancellation, or returned what a planner must not return |
| `PresentationStarted` | 500 | `Presentation` | the presenter is about to be given a plan, of whatever kind |
| `PresentationCompleted` | 501 | `Presentation` | the presenter carried a plan out: its task completed successfully |
| `PresentationFailed` | 502 | `Presentation` | the presenter did not carry a plan out: its call threw, or its task did not complete successfully, as for a cancellation |
| `DiagnosticObserverFailed` | 1000 | `Diagnostics` | an observer of diagnostic events threw while it was given an event |

- **No kind has the number 0,** so that a kind that was never set is not taken for one: an event cannot be made with it.
- **The phases are** `RequestTransformation` 1, `RouteMatching` 2, `RequestPolicy` 3, `Planning` 4, `Presentation` 5 and `Diagnostics` 10. No phase has the number 0 either.
- **A failure of a step includes a cancellation.** A step that stops because the operation was cancelled throws, and is reported as failed.
- **The presentation kinds are for a plan of whatever kind:** a navigation, a Back, a reconciliation or a refresh.
- The numbers of the kinds and of the phases are fixed once released; code that stores one should store its name. A kind that is added takes a number that none has had.

## Data

The data of an event is a dictionary from a name to a value. `NavigationDiagnosticDataKeys` has the names the core library uses, each for one kind of value. Code that writes events of its own can use other names.

| Key | Name | The value is |
| --- | --- | --- |
| `DurationMs` | `durationMs` | how long a step took, in milliseconds, as a `double` |
| `ExceptionType` | `exceptionType` | the full name of the type of an exception, as a `string` |
| `ExceptionMessage` | `exceptionMessage` | the message of an exception, as a `string`. A message can contain anything, the values of a route included |
| `Reason` | `reason` | the reason of a plan, as a `string`: a text the code that made the plan chose, which is to be fixed words |
| `Uri` | `uri` | the URI of a request, as a `string`. A URI can contain the values of a route |
| `RequestSource` | `requestSource` | the source of a request, as a `NavigationRequestSource` |
| `RequestDisposition` | `requestDisposition` | the disposition of a request, as a `RouterNavigationDisposition` |
| `WindowId` | `windowId` | the id of a window, as a `string`: a text the app chose |
| `RouteType` | `routeType` | the full name of the type of a route, as a `string`. It has no value of the route |
| `RouteTemplate` | `routeTemplate` | the text of a route template, as a `string`. A template has the names of its parameters, and no values |
| `RouteDiagnosticCode` | `routeDiagnosticCode` | the code of a route diagnostic, as a `string` |
| `PlanKind` | `planKind` | the kind of a plan, as a `NavigationPlanKind` |
| `ContextualFallback` | `contextualFallback` | whether a plan is a contextual fallback, as a `bool` |
| `PolicyType` | `policyType` | the full name of the type of a request policy, as a `string` |
| `RequestTransformerType` | `requestTransformerType` | the full name of the type of a request transformer, as a `string` |
| `OriginalKind` | `originalKind` | the kind of the event an observer was given when it threw, as a `NavigationDiagnosticEventKind`, in an event of the kind `DiagnosticObserverFailed` |

- **Some values can hold what an app's user entered or what a link carried:** a URI and the message of an exception can contain the values of a route.
- **Some values are texts the app chose:** a reason and the id of a window. A reason is to be fixed words, which is a rule for the code that writes it, and nothing checks it.
- **The others hold no value of a route:** the names of types, a template, a code, a duration, a flag and the values of the library's own enums.
- The names are compared ordinally and case-sensitively, and are fixed once released.
