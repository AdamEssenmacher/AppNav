using AdamE.AppNav.Routing;

namespace AdamE.AppNav.Requests;

internal sealed class RouteResolutionException : InvalidOperationException
{
    internal RouteResolutionException(string code)
        : base(code == RouteDiagnosticCodes.NotMatched
            ? "No route matched the request URI."
            : "The request URI contains an invalid route value.")
    {
        Code = code;
    }

    public string Code { get; }
}
