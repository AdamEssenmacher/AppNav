using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Policies;
using AdamE.AppNav.State;
using Microsoft.Extensions.Logging;

namespace AdamE.AppNav.Requests;

internal sealed class NavigationRequestPipeline
{
    private readonly NavigationRequestResolver _resolver;
    private readonly INavigationRequestTransformer[] _transformers;
    private readonly INavigationRequestPolicy[] _policies;
    private readonly int _redirectLimit;

    public NavigationRequestPipeline(
        NavigationRequestResolver resolver,
        IEnumerable<INavigationRequestTransformer> transformers,
        IEnumerable<INavigationRequestPolicy> policies,
        int redirectLimit)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        _resolver = resolver;
        _transformers = Snapshot(transformers, nameof(transformers));
        _policies = Snapshot(policies, nameof(policies));
        ArgumentOutOfRangeException.ThrowIfNegative(redirectLimit);
        _redirectLimit = redirectLimit;
    }

    private static T[] Snapshot<T>(IEnumerable<T> steps, string paramName) where T : class
    {
        ArgumentNullException.ThrowIfNull(steps, paramName);
        var copy = new List<T>();
        foreach (T step in steps)
        {
            if (step is null)
                throw new ArgumentException("A request pipeline step cannot be null.", paramName);

            copy.Add(step);
        }
        return copy.ToArray();
    }

    public async ValueTask<ResolvedNavigationRequest> RunAsync(
        RouterNavigationRequest request,
        NavigationState currentState,
        NavigationDiagnostics.Operation operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentNullException.ThrowIfNull(operation);

        HashSet<Target>? visited = null;
        int remaining = _redirectLimit;
        while (true)
        {
            bool redirected = false;
            foreach (INavigationRequestTransformer transformer in _transformers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var context = new NavigationRequestTransformContext(request, currentState, operation.OperationId);
                RouterNavigationRequest next = await TransformAsync(transformer, context, operation, cancellationToken)
                    .ConfigureAwait(false);
                redirected = Accept(next, NavigationDiagnosticDataKeys.RequestTransformerType, transformer);
                if (redirected)
                    break;
            }
            if (redirected)
                continue;

            cancellationToken.ThrowIfCancellationRequested();
            ResolvedNavigationRequest resolved = _resolver.Resolve(request, operation);
            foreach (INavigationRequestPolicy policy in _policies)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var context = new NavigationRequestPolicyContext(
                    request, resolved.Route, resolved.Metadata, currentState, operation.OperationId);
                // Checking the destination can call the app's equality functions.
                cancellationToken.ThrowIfCancellationRequested();
                RouterNavigationRequest next = await ApplyAsync(policy, context, operation, cancellationToken)
                    .ConfigureAwait(false);
                redirected = Accept(next, NavigationDiagnosticDataKeys.PolicyType, policy);
                if (redirected)
                    break;

                resolved = resolved.WithSameTargetRequest(request);
            }
            if (redirected)
                continue;

            cancellationToken.ThrowIfCancellationRequested();
            return resolved;
        }

        // Both kinds of step advance the same request. Only a change of target starts a new pass.
        bool Accept(RouterNavigationRequest next, string key, object step)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = new Target(request.Route, request.Uri);
            var target = new Target(next.Route, next.Uri);
            bool redirected = !current.Equals(target);
            if (redirected)
            {
                if (remaining == 0)
                {
                    const string message = "The navigation exceeded its redirect limit.";
                    var error = new InvalidOperationException(message);
                    Write(operation, NavigationDiagnosticEventKind.RedirectLimitExceeded, message,
                        LogLevel.Error, key, step, error);
                    throw error;
                }

                // Until the first redirect, the current target still equals the original one.
                // A navigation without redirects never has to hash an application route.
                visited ??= [current];
                if (!visited.Add(target))
                {
                    const string message = "The navigation encountered a redirect loop.";
                    var error = new InvalidOperationException(message);
                    Write(operation, NavigationDiagnosticEventKind.RedirectLoopDetected, message,
                        LogLevel.Error, key, step, error);
                    throw error;
                }

                remaining--;
                Write(operation, NavigationDiagnosticEventKind.RedirectAccepted, "The navigation accepted a redirect.",
                    LogLevel.Information, key, step);
            }
            request = next;
            return redirected;
        }
    }

    private readonly record struct Target(AppRoute? Route, Uri? Uri)
    {
        public bool Equals(Target other)
        {
            return UriText.Same(Uri, other.Uri) && Equals(Route, other.Route);
        }

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Route);
            UriText.AddTo(ref hash, Uri);
            return hash.ToHashCode();
        }
    }

    private static async ValueTask<RouterNavigationRequest> TransformAsync(
        INavigationRequestTransformer transformer,
        NavigationRequestTransformContext context,
        NavigationDiagnostics.Operation operation,
        CancellationToken cancellationToken)
    {
        const string key = NavigationDiagnosticDataKeys.RequestTransformerType;
        Write(operation, NavigationDiagnosticEventKind.RequestTransformStarted, "Transforming the request.",
            LogLevel.Debug, key, transformer);
        RouterNavigationRequest next;
        try
        {
            next = await transformer.TransformAsync(context, cancellationToken).ConfigureAwait(false);
            Validate(context.Request, next);
        }
        catch (Exception exception)
        {
            Write(operation, NavigationDiagnosticEventKind.RequestTransformFailed, "The request transformer failed.",
                LogLevel.Error, key, transformer, exception);
            throw;
        }

        Write(operation, NavigationDiagnosticEventKind.RequestTransformCompleted, "The request transformer completed.",
            LogLevel.Information, key, transformer);
        return next;
    }

    private static async ValueTask<RouterNavigationRequest> ApplyAsync(
        INavigationRequestPolicy policy,
        NavigationRequestPolicyContext context,
        NavigationDiagnostics.Operation operation,
        CancellationToken cancellationToken)
    {
        const string key = NavigationDiagnosticDataKeys.PolicyType;
        Write(operation, NavigationDiagnosticEventKind.RequestPolicyStarted, "Applying the request policy.",
            LogLevel.Debug, key, policy);
        RouterNavigationRequest next;
        try
        {
            next = await policy.ApplyAsync(context, cancellationToken).ConfigureAwait(false);
            Validate(context.Request, next);
        }
        catch (Exception exception)
        {
            Write(operation, NavigationDiagnosticEventKind.RequestPolicyFailed, "The request policy failed.",
                LogLevel.Error, key, policy, exception);
            throw;
        }

        Write(operation, NavigationDiagnosticEventKind.RequestPolicyCompleted, "The request policy completed.",
            LogLevel.Information, key, policy);
        return next;
    }

    private static void Validate(RouterNavigationRequest request, RouterNavigationRequest? next)
    {
        if (next is null)
            throw new InvalidOperationException("A request transformer or policy returned no request.");

        if (next.Source != request.Source || next.Timestamp != request.Timestamp || next.Provenance != request.Provenance)
        {
            throw new InvalidOperationException(
                "A request transformer or policy changed the source, timestamp or provenance of the request.");
        }
    }

    private static void Write(
        NavigationDiagnostics.Operation operation,
        NavigationDiagnosticEventKind kind,
        string message,
        LogLevel severity,
        string key,
        object step,
        Exception? exception = null)
    {
        try
        {
            if (!operation.MayHaveOutputs)
                return;

            var data = new Dictionary<string, object?>(StringComparer.Ordinal) { [key] = step.GetType().FullName };
            if (exception is not null)
                data[NavigationDiagnosticDataKeys.ExceptionType] = exception.GetType().FullName;

            operation.Write(new NavigationDiagnosticEvent(
                kind, operation.OperationId, message, TimeProvider.System.GetUtcNow(), severity, data));
        }
        catch (Exception)
        {
            // Even a failure to construct the event must leave the callback's outcome intact.
        }
    }
}
