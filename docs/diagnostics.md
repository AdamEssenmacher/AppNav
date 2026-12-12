# Diagnostics

Diagnostics report what happens while an operation is carried out, as a series of events that tests, logs and tracing can read. [The path of one navigation](architecture.md#the-path-of-one-navigation) says where they come from. This page describes [the event](#the-event), its [kinds and phases](#kinds-and-phases), the names of its [data](#data), [what is written of an event](#what-is-written-of-an-event), [how to observe events](#observing-events) and [logging and tracing](#logging-and-tracing). The types are in the `AdamE.AppNav.Diagnostics` namespace.

An app can subscribe to events on a `NavigationDiagnostics`, give it a logger and listen to AppNav's activity source. The internal request pipeline writes [transformer and policy events](#transformer-and-policy-events) and [redirect events](#redirect-events). The resolver writes [route matching events](#route-matching-events). The [router example](router.md#navigate-to-a-route-or-a-link) shows how to receive events during a navigation.

[Replaying through the router](requests.md#replay-through-the-router-after-a-restart) starts a separate navigation for each call to `NavigateAsync`. Its events include the policy calls and any redirects. An operation can complete after a redirect to sign-in, so completion alone cannot tell you whether the store still holds the request. The standalone replayer emits no events for leases or acknowledgements.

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
| `OperationId` | the id of the operation the event belongs to. The code that writes events gives the events of one operation the same id, which is to be an id that says nothing, such as a generated GUID |
| `Message` | a text for a person to read that says what happened, in fixed words |
| `Timestamp` | when it happened |
| `Severity` | how much the event matters, as a `LogLevel` |
| `Data` | what varies, each value under a name |

- **An event only reports.** The result or the exception of an operation is what counts, and nothing that is done with an event changes it.
- **The message is fixed words, and what varies is in the data.** A message must not contain a value of a route, of metadata or of a link: those belong in the data, each under a name, so that what is written of an event can leave a value out without changing its words. The example's message is the same for every plan, and the type of the route is in its data.
- **The operation id is an id that says nothing.** It is written with the event whatever is left out of the data, so it is to be an opaque id, such as a generated GUID, and not one made from a value of a route, of metadata or of a link, as the number of an order is. This is a rule for the code that writes events, and nothing checks it.
- **The phase is not given with an event.** It is read from the kind, so an event cannot have a phase that its kind does not belong to.
- **The severity is any value of `LogLevel` but `None`,** which is not a severity but the word for writing nothing.
- **The data is copied when the event is made,** so a later change to the dictionary that was given does not change the event. The event looks up names ordinally and case-sensitively. If the source dictionary treats two names that are ordinally equal as distinct, the event keeps the last value the dictionary enumerates for that name. The order in which the event’s data is enumerated is not defined. A value can be `null`. An event with no data has data that is empty, and never `null`.
- `new NavigationDiagnosticEvent(kind, operationId, message, timestamp, severity)` has no data, and `new NavigationDiagnosticEvent(kind, operationId, message, timestamp, severity, data)` gives every part; the data can be `null`.
- **The arguments are checked in the order they are given.** A kind that is not a value of `NavigationDiagnosticEventKind` throws `ArgumentOutOfRangeException` whose `ParamName` is `kind`. An operation id or a message that is `null` throws `ArgumentNullException`, and one that is empty or only white space throws `ArgumentException`; both are otherwise kept exactly as given. A severity that is not a value of `LogLevel`, or is `None`, throws `ArgumentOutOfRangeException` whose `ParamName` is `severity`. Data with a name that is empty or only white space throws `ArgumentException` whose `ParamName` is `data`.
- An event is compared by reference: two events made from the same parts are different events. Its `ToString` prints only its full type name. The messages of the exceptions its constructors raise contain no operation id, no message and nothing of the data. For an undefined kind or severity, the exception message gives the number that was passed. For `LogLevel.None`, it gives the name `None`.
- An event is a class, not a record, so there is no `with` expression to copy it. Its parts and its data cannot be changed; only an object that is a value of its data can change, where that object can. An event is safe to share across threads to the same extent.

## Kinds and phases

A `NavigationDiagnosticEventKind` says what an event reports, and belongs to one `NavigationDiagnosticPhase`. The table lists the kinds the library reports.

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
| `OperationStarted` | 600 | `Operation` | a queued operation began its turn |
| `OperationCompleted` | 601 | `Operation` | an operation succeeded |
| `OperationFailed` | 602 | `Operation` | an operation failed, including by cancellation |
| `RedirectAccepted` | 700 | `Redirect` | the pipeline accepted a new target for the next pass |
| `RedirectLimitExceeded` | 701 | `Redirect` | the pipeline refused a redirect because no redirects remained |
| `RedirectLoopDetected` | 702 | `Redirect` | the pipeline refused a redirect to a previously visited target |
| `ReconciliationStarted` | 800 | `Reconciliation` | the router began checking the report |
| `ReconciliationCompleted` | 801 | `Reconciliation` | the router committed the state adopted by the presenter |
| `ReconciliationFailed` | 802 | `Reconciliation` | the report was stale or adoption failed |
| `RefreshStarted` | 900 | `Refresh` | the router is about to reapply its current state |
| `RefreshCompleted` | 901 | `Refresh` | the presenter reapplied the current state |
| `RefreshFailed` | 902 | `Refresh` | a refresh failed, including by cancellation |
| `DiagnosticObserverFailed` | 1000 | `Diagnostics` | an observer of diagnostic events threw while it was given an event |
| `BackStarted` | 1100 | `Back` | the router began checking Back |
| `BackCompleted` | 1101 | `Back` | the router committed a Back plan |
| `BackFailed` | 1102 | `Back` | Back failed, including by token cancellation |
| `BackCanceled` | 1103 | `Back` | the requesting modal was stale or a policy vetoed the plan |
| `BackUnhandled` | 1104 | `Back` | the navigator returned no plan |
| `BackPolicyStarted` | 1200 | `BackPolicy` | a policy is about to check the candidate Back |
| `BackPolicyCompleted` | 1201 | `BackPolicy` | a policy returned a decision, including a veto |
| `BackPolicyFailed` | 1202 | `BackPolicy` | a Back policy threw, including by cancellation |

- **No kind has the number 0,** so that a kind that was never set is not taken for one: an event cannot be made with it.
- **The phases are** `RequestTransformation` 1, `RouteMatching` 2, `RequestPolicy` 3, `Planning` 4, `Presentation` 5, `Operation` 6, `Redirect` 7, `Reconciliation` 8, `Refresh` 9, `Diagnostics` 10, `Back` 11 and `BackPolicy` 12. No phase has the number 0 either.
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
| `ReconciliationSource` | `reconciliationSource` | the user action reported by the presenter, as a `NavigationReconciliationSource` |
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

### Router events

The router starts a diagnostic operation when the [queue](architecture.md#operation-queue) runs the request. A request rejected before queuing or cancelled before its callback starts has no operation events or activity because the router ran no work for it. Every event in a turn shares the same opaque operation id, also available on the contexts passed to callbacks and, for a commit, on the result and any retained history entry.

| Step | Start (`Debug`) | Success (`Information`) | Failure (`Error`) |
| --- | --- | --- | --- |
| Operation | `OperationStarted` | `OperationCompleted` | `OperationFailed` |
| Back | `BackStarted` | `BackCompleted`, `BackCanceled` or `BackUnhandled` | `BackFailed` |
| Back policy | `BackPolicyStarted` | `BackPolicyCompleted` | `BackPolicyFailed` |
| Refresh | `RefreshStarted` | `RefreshCompleted` | `RefreshFailed` |
| Reconciliation | `ReconciliationStarted` | `ReconciliationCompleted` | `ReconciliationFailed` |
| Planning | `PlanningStarted` | `PlanningCompleted` | `PlanningFailed` |
| Presentation | `PresentationStarted` | `PresentationCompleted` | `PresentationFailed` |

For [Back](back.md#run-a-back), the operation and Back start events carry the source. The router checks the requesting modal before calling the navigator. Each policy runs only for a candidate. A veto completes the policy normally. A veto or stale modal produces `BackCanceled`, and no candidate produces `BackUnhandled`. Both end with `OperationCompleted` without presentation. A successful presentation and commit produce `BackCompleted` before `OperationCompleted`. A thrown exception, including token cancellation, produces `BackFailed` and `OperationFailed`.

For a [refresh](router.md#show-the-current-state), the router emits `OperationStarted` and `RefreshStarted` before presentation, followed on success by `RefreshCompleted` and `OperationCompleted` after the presentation events. All six events for a successful refresh carry the plan kind `Refresh` and a false contextual fallback flag. There is no request, planning event or commit. Failure events include the exception type.

For navigation, `OperationStarted` includes the original request source and disposition. Planning events include the resolved route type. Planning completion, all presentation events and operation completion include the plan kind and contextual fallback flag. Failures include the exception type. The router publishes state and history before either completion event for presentation or the operation.

The router checks for cancellation after constructing each context and before the start event for that call. If an observer cancels during that event, the callback receives the cancelled token. An invalid plan counts as a planning failure. A cancellation between calls or an exception constructing a context fails the operation without reporting a failure for a call that never started.

### Presenter reports

A [report](router.md#presenter-reports) starts an operation only when the queue admits it. A superseded waiting report or one received after disposal starts produces no activity or events.

`OperationStarted` and all three reconciliation events include `RequestSource` set to `HostReconciliation`, the presenter's `ReconciliationSource` and the report's `Reason` if supplied. Safe mode keeps that reason, so use fixed words without route or link values.

- On success, `ReconciliationStarted` precedes presentation. After the commit the router writes `PresentationCompleted`, `ReconciliationCompleted` and `OperationCompleted` in order.
- A stale base gives `ReconciliationStarted`, `ReconciliationFailed` and `OperationFailed` without any presentation events.
- A presenter that refuses the plan gives `PresentationFailed`, then `ReconciliationFailed` and `OperationFailed`. Failures include the exception type.

### Transformer and policy events

For each [transformer](transformers.md) or [policy](policies.md) call, the pipeline tries to write a start event followed by a completion or failure event. Delivery is best effort. Subscriptions and log filters can differ between events. Redirects can cause several calls to the same transformer or policy, all under the same operation id.

| Call | Start (`Debug`) | Valid return (`Information`) | Failure (`Error`) | Data key on both events |
| --- | --- | --- | --- | --- |
| `TransformAsync` | `RequestTransformStarted` | `RequestTransformCompleted` | `RequestTransformFailed` | `RequestTransformerType` |
| `ApplyAsync` | `RequestPolicyStarted` | `RequestPolicyCompleted` | `RequestPolicyFailed` | `PolicyType` |

The pipeline builds the context before writing the start event. If an observer cancels the operation during that event, the callback still receives the cancelled token. If the call throws, including for cancellation, the failure event adds `ExceptionType`. Returning `null` or changing the source, the instant the request arrived or its provenance also produces a failure event with `InvalidOperationException` as the exception type.

A completion event means the returned request passed those checks. The pipeline can still stop for cancellation, a redirect loop or the redirect limit. It can also stop if a route's `Equals` throws while comparing targets or its `GetHashCode` throws while checking a redirect for a loop. None of these outcomes produces a failure event for the completed call.

### Redirect events

When a transformer or policy changes the target, the pipeline reports its decision after the callback's completion event. The [redirect checks](architecture.md#the-path-of-one-navigation) apply across all passes of the same operation.

- `RedirectAccepted` (`Information`) precedes the next pass through the pipeline.
- `RedirectLimitExceeded` (`Error`) takes precedence even if the target would also form a loop.
- `RedirectLoopDetected` (`Error`) means the target was visited before and the limit still allowed another redirect.

Each event identifies the callback by `RequestTransformerType` or `PolicyType`. Both refusals add `ExceptionType` for the `InvalidOperationException` that fails the operation. Even in full mode, redirect events include neither target. An unchanged target, cancellation observed before the checks or an exception comparing or hashing targets produces no redirect event.

### Route matching events

The internal resolver writes `RouteMatchingStarted` with the transformed request's `Uri.OriginalString` under `Uri`, which [safe mode](#what-is-written-of-an-event) removes. One event follows for the [result of matching](routing.md#when-a-match-fails).

| Outcome | Event | Data keys |
| --- | --- | --- |
| A route matched | `RouteMatched` | `RouteTemplate`, `RouteType` |
| No template matched and a fallback was supplied | `RouteFallbackSelected` | `RouteDiagnosticCode`, `RouteType` |
| No template matched and there was no fallback | `RouteNotMatched` | `RouteDiagnosticCode` |
| A value was invalid | `RouteMatchingFailed` | `RouteDiagnosticCode`, `RouteTemplate` |
| Matching threw | `RouteMatchingFailed` | `ExceptionType` |

A typed target skips matching. A [policy](policies.md#the-policy) that keeps the target causes no further matching events.

## What is written of an event

The data of an event can hold what the app's user entered and what a link carried, which does not belong in a log that leaves the device. So an event is not always written as it was made: a `NavigationDiagnosticDataMode` says how much of its data is written, and an `INavigationDiagnosticRedactor` is a rule for what is written of an event that an app can write for itself.

| Mode | Number | What is written |
| --- | --- | --- |
| `Safe` | 0 | only the data the library has listed to keep: the names that hold no value of a route, and a reason, which is to be fixed words. It is what `NavigationDiagnosticRedactors.Safe` leaves of an event. It is the mode where none is chosen |
| `Full` | 1 | everything: an event as it was made, with all its data. It is for finding a fault on a developer's own machine |

`NavigationDiagnosticRedactors.Safe` is the redactor the library has itself. It keeps an entry of the data only where its name is listed below and its value is what is listed with that name.

```csharp
using AdamE.AppNav.Diagnostics;
using Microsoft.Extensions.Logging;

var failed = new NavigationDiagnosticEvent(
    NavigationDiagnosticEventKind.RouteMatchingFailed,
    operationId: "operation-2",
    message: "A value of the link is not valid.",
    timestamp: new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero),
    severity: LogLevel.Error,
    data: new Dictionary<string, object?>
    {
        [NavigationDiagnosticDataKeys.Uri] = "https://example.com/orders/jane@example.com",
        [NavigationDiagnosticDataKeys.ExceptionType] = "System.FormatException",
        [NavigationDiagnosticDataKeys.ExceptionMessage] = "'jane@example.com' is not a number.",
        ["customer"] = "jane@example.com",
    });

NavigationDiagnosticEvent safe = NavigationDiagnosticRedactors.Safe.Redact(failed);

Console.WriteLine(safe.Message);                                              // A value of the link is not valid.
Console.WriteLine(safe.Data.Count);                                           // 1
Console.WriteLine(safe.Data.ContainsKey(NavigationDiagnosticDataKeys.Uri));   // False
Console.WriteLine(safe.Data[NavigationDiagnosticDataKeys.ExceptionType]);     // System.FormatException
Console.WriteLine(failed.Data.Count);                                         // 4
```

| Key | What the safe redactor does with it |
| --- | --- |
| `DurationMs` | keeps it with a `double`, whatever number it is |
| `ExceptionType`, `Reason`, `RouteType`, `RouteTemplate`, `RouteDiagnosticCode`, `PolicyType`, `RequestTransformerType` | keeps it with a `string`, whatever text it is |
| `RequestSource` | keeps it with a value of `NavigationRequestSource` |
| `ReconciliationSource` | keeps it with a value of `NavigationReconciliationSource` |
| `RequestDisposition` | keeps it with a value of `RouterNavigationDisposition` |
| `PlanKind` | keeps it with a value of `NavigationPlanKind` |
| `ContextualFallback` | keeps it with a `bool` |
| `OriginalKind` | keeps it with a value of `NavigationDiagnosticEventKind` |
| `Uri`, `ExceptionMessage`, `WindowId` | leaves it out, whatever its value |
| any other name | leaves it out, whatever its value |

- **The redactor keeps what is listed, and leaves out everything else.** The list says what is kept, and a name needs no listing to be left out: the names that code which writes events of its own uses are left out. The names are compared ordinally and case-sensitively, so the name of the key `RouteType` is `routeType`, and a value under `RouteType` is left out.
- **A value that is not what is listed with its name is left out,** a value that is `null` included. A duration that is an `int` and a plan kind that is a `string` are left out. A value of an enum is one of the values the enum defines: a number of the type of the enum that is none of them, as `(NavigationPlanKind)999`, is left out.
- **Nothing of a URI is kept, not its scheme either.** Every part of a URI is text that the link or the app's user chose: the host of a link with a custom scheme can be a word of its path, as `settings` in `myapp://settings/profile`, and what comes before the first colon of a text someone typed, as `jane.doe:profile`, reads as a scheme.
- **The parts of the event are kept.** The event that is returned has the same kind, operation id, message, timestamp and severity, and the data that is left. An entry that is kept is kept as it is. The event that was given is not changed.
- **Where nothing is left out, the event that was given is returned itself.** So an event the redactor returned is returned itself when it is given again.
- **The redactor cannot check a text.** It keeps the operation id of an event, which is to be an id that says nothing, such as a generated GUID, and its message and a reason, which are to be fixed words; and it keeps the names of types, a template and a code as the texts they are. So what it leaves holds no value of a route only as far as the code that made the event kept the rules for these texts: an operation id that was made from the number of an order is written with that number.
- The redactor holds nothing that changes, and is safe to call from several threads at once. An event that is `null` throws `ArgumentNullException`.

### A redactor of an app's own

An app with a rule of its own for what is written of an event writes an `INavigationDiagnosticRedactor`. Its `Redact` is given an event and returns the event to write in its place.

```csharp
using AdamE.AppNav.Diagnostics;
using Microsoft.Extensions.Logging;

var planned = new NavigationDiagnosticEvent(
    NavigationDiagnosticEventKind.PlanningCompleted,
    operationId: "operation-3",
    message: "The planner returned a plan.",
    timestamp: new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero),
    severity: LogLevel.Debug,
    data: new Dictionary<string, object?>
    {
        [NavigationDiagnosticDataKeys.RouteType] = "MyApp.Routes.ItemRoute",
        [NavigationDiagnosticDataKeys.Reason] = "Canonical state",
    });

NavigationDiagnosticEvent written = new WithoutReasons().Redact(planned);

Console.WriteLine(written.Data.Count);                                        // 1
Console.WriteLine(written.Data.ContainsKey(NavigationDiagnosticDataKeys.Reason));   // False
Console.WriteLine(written.Kind);                                              // PlanningCompleted

sealed class WithoutReasons : INavigationDiagnosticRedactor
{
    public NavigationDiagnosticEvent Redact(NavigationDiagnosticEvent diagnosticEvent)
    {
        if (!diagnosticEvent.Data.ContainsKey(NavigationDiagnosticDataKeys.Reason))
            return diagnosticEvent;

        var data = new Dictionary<string, object?>(diagnosticEvent.Data);
        data.Remove(NavigationDiagnosticDataKeys.Reason);
        return new NavigationDiagnosticEvent(
            diagnosticEvent.Kind,
            diagnosticEvent.OperationId,
            diagnosticEvent.Message,
            diagnosticEvent.Timestamp,
            diagnosticEvent.Severity,
            data);
    }
}
```

- **A redactor returns the event to write:** the one it was given, where it has nothing to change, or a new one made from it. An event cannot be changed, so a redactor never changes the one it is given.
- **A redactor changes the data, and nothing else.** The event it returns has the kind, the operation id, the message, the timestamp and the severity of the event it was given. It can leave an entry out, put another value in its place, or add one.
- **A redactor does not return `null`, and does not throw to leave an event out.** It cannot keep an event from being written, only choose what is written of it.
- **A redactor does not wait, and does not navigate.** It is called while an operation is carried out, on whatever thread that is, and from several threads at once: it holds nothing that changes, or guards what it holds.

### Choosing what observers, logs and traces receive

`NavigationDiagnostics` redacts an event once for all three. It writes the result to the log and trace before calling the observers. It skips redaction when there are no observers, the logger is absent or disabled for that severity, and no activity is collecting the event.

`DataMode` gives the mode chosen when the `NavigationDiagnostics` was made. An undefined mode throws `ArgumentOutOfRangeException`. To leave out reasons as well as what the safe redactor leaves out, pass the redactor from [the example above](#a-redactor-of-an-apps-own) as `new NavigationDiagnostics(redactor: new WithoutReasons())`.

- In **`Safe`**, the default, the safe redactor runs first. If the app supplies a redactor, it sees only what the safe redactor kept. The safe redactor runs again on what the app returns. For example, if the app adds a URI under `NavigationDiagnosticDataKeys.Uri`, that entry is still left out of all three.
- In **`Full`**, the app's redactor gets the whole event. What it returns goes to all three. Without a redactor, even a URI or an exception message can reach the log and trace.

In either mode, if the app's redactor throws, returns `null` or changes the kind, operation id, message, timestamp (including its offset) or severity, all three get the original event's kind, operation id, message, timestamp and severity with **empty data**.

## Observing events

Call `Subscribe` with the code to run for each event. Keep the subscription for as long as the observer is to receive events. A `using` declaration ends the subscription when the code leaves its scope.

```csharp
using AdamE.AppNav.Diagnostics;

var diagnostics = new NavigationDiagnostics();
using IDisposable subscription = diagnostics.Subscribe(e =>
    Console.WriteLine($"{e.OperationId} {e.Kind}"));

Console.WriteLine(diagnostics.DataMode);   // Safe
```

The example prints only `Safe`. Making an event, as in the examples above, does not send it to an observer.

- **Each call subscribes one observer.** Subscribing the same observer twice gives it each event twice. Disposing one subscription leaves the other in place. Disposing it again does nothing. `Subscribe` throws `ArgumentNullException` for a `null` observer and `ArgumentException` for a delegate with more than one entry in its invocation list. Subscribe each separately.
- **The list of observers is taken before checking the logger or redacting the event.** The observers get the same redacted event in the order they subscribed. Subscribing or disposing a subscription in a logger, redactor or observer leaves that list unchanged for both the event and [any reports of observer failures](#when-an-observer-throws). For example, an observer that disposes its own subscription and returns successfully still receives those reports.
- **An observer must be synchronous.** Do not pass an `async void` method or an `async` lambda to `Subscribe`. It takes an `Action<NavigationDiagnosticEvent>`, so an `async` lambda also returns `void`. Exceptions from either bypass the caller, so `NavigationDiagnostics` cannot catch or report them.
- **Observers run on the thread that writes the event.** Keep the work short. Two threads can write events at once, so the same observer can run on both at once. If a redactor, logger, activity listener or observer causes another event to be written to the same `NavigationDiagnostics` on the same thread before the first call returns, that event is ignored.
- **An operation started synchronously in one of those callbacks goes untraced** if it starts on the same thread and uses the same `NavigationDiagnostics`. For example, if an observer starts a fallback navigation this way, the fallback gets no activity for its entire lifetime. Once the outer call returns, later events of the fallback can reach observers and the logger, but they still produce no trace events.

### When an observer throws

If an observer throws synchronously, `NavigationDiagnostics` catches the exception and the remaining observers still get the event. Once all have had it, the observers on the original list that returned successfully receive one `DiagnosticObserverFailed` event for each subscription that threw, in subscription order. The reports also go to the log and trace, even if every observer threw. If all threw and neither the log nor the trace takes the reports, the reports skip redaction and delivery. For example, if the first and third of three observers throw, the second receives the original event and then two reports.

Each report has the same operation id, the current time in UTC, severity `Error` and the message “A diagnostic observer threw an exception.” Its only data before redaction is the original event's kind under `NavigationDiagnosticDataKeys.OriginalKind`, as a `NavigationDiagnosticEventKind`. It carries no details of the exception. The same rules for redaction apply to the report. If an observer throws synchronously while receiving a report, the exception is caught and no further report is made for it.

## Logging and tracing

If a logger throws synchronously while checking a level or writing an entry, AppNav can still trace the event and call the observers. If an activity listener throws synchronously while sampling, starting or stopping an activity, that operation's trace may be lost. If a listener throws while AppNav creates its shared activity source, tracing stays off for that load of the library. Logging and observers still work. Only a failure of a subscribed observer gives rise to a `DiagnosticObserverFailed` event.

### Logging

Give `NavigationDiagnostics` the app's `ILogger` when you make it. The default is `null`, which turns logging off. Here a small logger writes a line for each event of severity `Warning` or higher.

```csharp
using AdamE.AppNav.Diagnostics;
using Microsoft.Extensions.Logging;

var diagnostics = new NavigationDiagnostics { Logger = new WarningLogger() };
Console.WriteLine(diagnostics.Logger.IsEnabled(LogLevel.Debug));   // False
Console.WriteLine(diagnostics.Logger.IsEnabled(LogLevel.Error));   // True

sealed class WarningLogger : ILogger
{
    public bool IsEnabled(LogLevel logLevel) =>
        logLevel is >= LogLevel.Warning and < LogLevel.None;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
            Console.WriteLine($"{logLevel} {eventId.Name} {formatter(state, exception)}");
    }
}
```

`NavigationDiagnostics` checks `IsEnabled` for the severity of each event, including `Error` for a report of an observer failure. A logger can therefore receive the report even if it left out the original event. The log level is the severity. The `EventId` has the number and name of the kind, say `401` and `PlanningCompleted`. The exception argument is `null`. The formatter returns just the message. The state has no `{OriginalFormat}` entry. To read the operation id and the data, read the [structured state](#fields-in-the-log-and-trace).

### Tracing

Listen to the `ActivitySource` named by `NavigationDiagnostics.ActivitySourceName` (`AdamE.AppNav`). This listener asks for all the data and prints the operation id and the names of the events when an activity stops. Keep it registered for as long as the app is to collect traces.

```csharp
using System.Diagnostics;
using AdamE.AppNav.Diagnostics;

using var listener = new ActivityListener
{
    ShouldListenTo = source => source.Name == NavigationDiagnostics.ActivitySourceName,
    Sample = (ref ActivityCreationOptions<ActivityContext> options) =>
        ActivitySamplingResult.AllData,
    ActivityStopped = activity =>
    {
        Console.WriteLine(activity.GetTagItem("OperationId"));
        foreach (ActivityEvent entry in activity.Events)
            Console.WriteLine(entry.Name);
    },
};
ActivitySource.AddActivityListener(listener);
```

AppNav asks the source for one activity named `AppNav.Navigation` of kind `Internal` per operation. It skips this step for [an operation started synchronously by a diagnostics callback](#observing-events) on the same thread and the same `NavigationDiagnostics`. When an activity starts, its parent is the activity that was current when the operation began, if any. AppNav stops its own activity when the operation ends.

- **Sampling determines what is collected.** Without a listener, no activity is started. Sampling only for propagation collects no event data. When the activity requests all data, it gets the operation id in the `OperationId` tag.
- **An event belongs to its operation.** AppNav records it only on the active operation's own activity, while that activity is collecting data and the operation ids match. If the activity is absent or stopped, AppNav never writes the event to an unrelated `Activity.Current`. Observers and logging work independently of sampling.
- **Each event is an `ActivityEvent`** with the name of the kind, the timestamp of the event and the [tags below](#fields-in-the-log-and-trace). If the timestamp is `default(DateTimeOffset)`, `ActivityEvent` uses the current time. The `Timestamp` tag still holds the original value.

### Fields in the log and trace

The log state is an `IReadOnlyList<KeyValuePair<string, object?>>`. The tags of each `ActivityEvent` have the same fields as the log state. For example, the [planning event above](#the-event) has these fields in the default mode.

| Field | Type | Example |
| --- | --- | --- |
| `OperationId` | `string` | `operation-1` |
| `Kind` | `string` | `PlanningCompleted` |
| `Phase` | `string` | `Planning` |
| `Severity` | `string` | `Debug` |
| `Message` | `string` | `The planner returned a plan.` |
| `Timestamp` | `DateTimeOffset` | `2026-01-02T12:00:00+00:00` |
| `data.routeType` | `string` | `MyApp.Routes.ItemRoute` |
| `data.contextualFallback` | `bool` | `false` |

Each entry left after redaction has its original name prefixed with `data.`, so even a key named `Message` cannot replace the message. The value keeps its type. For instance, `data.originalKind` holds a `NavigationDiagnosticEventKind`. What a logging provider or a trace exporter stores or displays is up to it.
