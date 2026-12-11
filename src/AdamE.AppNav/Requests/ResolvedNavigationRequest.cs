namespace AdamE.AppNav.Requests;

internal sealed class ResolvedNavigationRequest
{
    // Keep even the query entries that the request overrides. A later policy can remove an override.
    private readonly RouteMetadata _query;

    internal ResolvedNavigationRequest(
        RouterNavigationRequest request,
        AppRoute route,
        RouteMetadata query,
        bool usedFallback = false)
    {
        Request = request;
        Route = route;
        _query = query;
        Metadata = request.Metadata.WithMissingEntriesFrom(query);
        UsedFallback = usedFallback;
    }

    public RouterNavigationRequest Request { get; }

    public AppRoute Route { get; }

    public RouteMetadata Metadata { get; }

    public bool UsedFallback { get; }

    // The caller has already compared targets. Keep the resolved route even for a distinct, equal typed target.
    public ResolvedNavigationRequest WithSameTargetRequest(RouterNavigationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ReferenceEquals(request, Request)
            ? this
            : new ResolvedNavigationRequest(request, Route, _query, UsedFallback);
    }
}
