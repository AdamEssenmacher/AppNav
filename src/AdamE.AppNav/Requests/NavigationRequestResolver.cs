using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Routing;
using Microsoft.Extensions.Logging;

namespace AdamE.AppNav.Requests;

internal sealed class NavigationRequestResolver
{
    private readonly RouteTable _routeTable;
    private readonly AppRoute? _fallback;

    public NavigationRequestResolver(RouteTable routeTable, AppRoute? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(routeTable);
        _routeTable = routeTable;
        _fallback = fallback;
    }

    public ResolvedNavigationRequest Resolve(RouterNavigationRequest request, NavigationDiagnostics.Operation operation)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(operation);

        if (request.Route is { } route)
            return new ResolvedNavigationRequest(request, route, RouteMetadata.Empty);

        Uri uri = request.Uri!;
        Write(operation, NavigationDiagnosticEventKind.RouteMatchingStarted, "Matching the request URI.",
            LogLevel.Debug, uri: uri);

        RouteMatchResult match;
        try
        {
            match = _routeTable.Match(uri);
        }
        catch (Exception exception)
        {
            Write(operation, NavigationDiagnosticEventKind.RouteMatchingFailed, "Route matching threw an exception.",
                LogLevel.Error, exception: exception);
            throw;
        }

        if (match.IsSuccess)
        {
            Write(operation, NavigationDiagnosticEventKind.RouteMatched, "The request URI matched a route.",
                LogLevel.Information, route: match.Route, definition: match.Definition);
            return new ResolvedNavigationRequest(request, match.Route, match.Metadata);
        }

        string code = match.Diagnostics[0].Code;
        if (match.Definition is null && code == RouteDiagnosticCodes.NotMatched)
        {
            if (_fallback is not null)
            {
                Write(operation, NavigationDiagnosticEventKind.RouteFallbackSelected, "Selected the fallback route.",
                    LogLevel.Information, route: _fallback, code: code);
                return new ResolvedNavigationRequest(request, _fallback, RouteMetadata.Empty, usedFallback: true);
            }

            Write(operation, NavigationDiagnosticEventKind.RouteNotMatched, "No route matched the request URI.",
                LogLevel.Warning, code: code);
        }
        else
        {
            Write(operation, NavigationDiagnosticEventKind.RouteMatchingFailed, "Route matching failed.",
                LogLevel.Error, definition: match.Definition, code: code);
        }

        throw new RouteResolutionException(code);
    }

    private static void Write(
        NavigationDiagnostics.Operation operation,
        NavigationDiagnosticEventKind kind,
        string message,
        LogLevel severity,
        Uri? uri = null,
        AppRoute? route = null,
        RouteDefinition? definition = null,
        string? code = null,
        Exception? exception = null)
    {
        // Event construction is also best effort. Even in Full mode never ask application code for a message
        // or a formatted route, or forward a route diagnostic's data.
        try
        {
            if (!operation.MayHaveOutputs)
                return;

            var data = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (uri is not null)
                data[NavigationDiagnosticDataKeys.Uri] = uri.OriginalString;
            if (route is not null)
                data[NavigationDiagnosticDataKeys.RouteType] = route.GetType().FullName;
            if (definition is not null)
                data[NavigationDiagnosticDataKeys.RouteTemplate] = definition.Template.Value;
            if (code is not null)
                data[NavigationDiagnosticDataKeys.RouteDiagnosticCode] = code;
            if (exception is not null)
                data[NavigationDiagnosticDataKeys.ExceptionType] = exception.GetType().FullName;

            operation.Write(new NavigationDiagnosticEvent(
                kind, operation.OperationId, message, TimeProvider.System.GetUtcNow(), severity, data));
        }
        catch (Exception)
        {
            // Preserve the matching outcome, including any original exception.
        }
    }
}
