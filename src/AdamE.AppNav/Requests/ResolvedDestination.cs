namespace AdamE.AppNav.Requests;

// The check that the contexts of a request policy and of a planner share: that the route and the metadata given are
// what the request resolved to, as far as that can be told without matching. The names of the parameters are the
// names the contexts' constructors use, which the exceptions report.
internal static class ResolvedDestination
{
    // Checks the request, then the route, then the metadata, each wholly before the next.
    public static void ThrowIfNotOf(RouterNavigationRequest request, AppRoute route, RouteMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(route);
        if (request.Route is { } requested && !requested.Equals(route))
        {
            throw new ArgumentException(
                "The request was made for a route, and the route given is not equal to it. The route of a context " +
                "is the one its request resolved to, which for a request made for a route is that route.",
                nameof(route));
        }

        ArgumentNullException.ThrowIfNull(metadata);
        if (request.Route is not null)
        {
            if (!request.Metadata.Equals(metadata))
            {
                throw new ArgumentException(
                    "The request was made for a route, and the metadata given is not equal to the request's. The " +
                    "metadata of a context is what its request resolved to, which for a request made for a route " +
                    "is the request's own.",
                    nameof(metadata));
            }
        }
        else if (!metadata.HasEveryEntryOf(request.Metadata))
        {
            throw new ArgumentException(
                "The request was made for a URI, and the metadata given lacks an entry of the request's metadata, " +
                "or has another value for one. The metadata of a context is what the request carried together with " +
                "what the match read from the link, a value of the request kept over the link's for the same key.",
                nameof(metadata));
        }
    }
}
