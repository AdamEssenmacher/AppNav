namespace AdamE.AppNav.Requests;

/// <summary>
/// One request to navigate: where to go, as a URI or as a route, the metadata that travels with it, how the request
/// arrived, which is its source, when it was made and its provenance, and how it is to be carried out, which is its
/// disposition and the window it is for.
/// </summary>
/// <remarks>
/// <para>
/// A request has exactly one target. A request made with <see cref="FromUri"/> has a <see cref="Uri"/>, which the
/// route table matches to find the route. One made with <see cref="FromRoute"/> or <see cref="FromRouteRequest"/>
/// has the <see cref="Route"/> already. The other of the two properties is <see langword="null"/>.
/// </para>
/// <para>
/// A request has one collection of <see cref="Metadata"/>, whichever its target. For a route it is the metadata of
/// the <see cref="AppRouteRequest"/> the request was made from, or the metadata given with the route. For a URI it
/// is metadata given beside the link, by the code that received it; the route table can read more from the link's
/// query when it matches it, and where both have a value for the same key, the value given with the request is the
/// one kept, since the code that made the request said it and a link can say anything.
/// </para>
/// <para>
/// Everything but the target says how the request arrived or how it is to be carried out, and none of it is part of
/// where the request asks to go: requests that differ only in those ask for the same destination. Where a
/// navigation ends can still differ, because a request transformer or a policy can send a request elsewhere by any
/// part of it, as a policy that asks a link from outside the app to sign in first does.
/// </para>
/// <para>
/// A request is immutable, and safe to share across threads as far as its route and the values of its metadata are.
/// Two requests are equal when every part is equal, the time included. Two requests made at different times for
/// the same thing are not equal but are equivalent: <see cref="IsEquivalentTo"/> and
/// <see cref="EquivalenceComparer"/> compare every part but the time. A URI is compared by the text it was made
/// from, its <see cref="System.Uri.OriginalString"/>, ordinally and case-sensitively, and by whether it is absolute,
/// as <see cref="NavigationRequestProvenance"/> compares its own.
/// </para>
/// <para>
/// A link, a route and metadata can carry values that are private to the user. So a request's
/// <see cref="object.ToString"/> prints nothing it holds, and the exceptions its own methods raise contain none of
/// it. Comparing and hashing a request calls the <see cref="object.Equals(object)"/> and
/// <see cref="object.GetHashCode"/> of its route and of the values of its metadata, which are the app's code: an
/// exception one of them throws is not the request's, and propagates unchanged, with whatever its message says.
/// </para>
/// </remarks>
public sealed class RouterNavigationRequest : IEquatable<RouterNavigationRequest>
{
    private RouterNavigationRequest(
        Uri? uri,
        AppRoute? route,
        RouteMetadata metadata,
        NavigationRequestSource source,
        RouterNavigationDisposition disposition,
        string? windowId,
        NavigationRequestProvenance? provenance,
        DateTimeOffset timestamp)
    {
        Uri = uri;
        Route = route;
        Metadata = metadata;
        Source = source;
        Disposition = disposition;
        WindowId = windowId;
        Provenance = provenance;
        Timestamp = timestamp;
    }

    /// <summary>
    /// Gets a comparer by which two requests are the same when every part but <see cref="Timestamp"/> is equal: the
    /// same request made at another time. It is for telling a repeat of a request from a different one, as a store
    /// that keeps whole requests does to keep one of each. It compares requests as they are held in memory: a store
    /// that keeps less of a request, as one that writes requests to disk can, compares what it keeps instead, so
    /// that a request read back and a repeat of it are the same to it.
    /// </summary>
    public static IEqualityComparer<RouterNavigationRequest> EquivalenceComparer { get; } = new Equivalence();

    /// <summary>
    /// Gets the URI to navigate to, or <see langword="null"/> when the target is a <see cref="Route"/>.
    /// </summary>
    public Uri? Uri { get; }

    /// <summary>
    /// Gets the route to navigate to, or <see langword="null"/> when the target is a <see cref="Uri"/>.
    /// </summary>
    public AppRoute? Route { get; }

    /// <summary>
    /// Gets the metadata that travels with the request. It has no entries when none was given.
    /// </summary>
    public RouteMetadata Metadata { get; }

    /// <summary>
    /// Gets where the request came from.
    /// </summary>
    public NavigationRequestSource Source { get; }

    /// <summary>
    /// Gets how the destination relates to where the app is.
    /// </summary>
    public RouterNavigationDisposition Disposition { get; }

    /// <summary>
    /// Gets the id of the window the request is for, or <see langword="null"/> for the active window.
    /// </summary>
    public string? WindowId { get; }

    /// <summary>
    /// Gets what is known of how the request reached the app, or <see langword="null"/> when nothing was given.
    /// </summary>
    public NavigationRequestProvenance? Provenance { get; }

    /// <summary>
    /// Gets when the request was made.
    /// </summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>
    /// Makes a request to navigate to a URI, which the route table matches to find the route.
    /// </summary>
    /// <param name="uri">The URI, absolute or relative.</param>
    /// <param name="source">Where the request came from.</param>
    /// <param name="metadata">
    /// Metadata given beside the link, or <see langword="null"/> for none. It is kept in preference to a value the
    /// link's own query has for the same key.
    /// </param>
    /// <param name="disposition">How the destination relates to where the app is.</param>
    /// <param name="windowId">
    /// The id of the window the request is for, or <see langword="null"/> for the active window; otherwise not
    /// empty and not only white space.
    /// </param>
    /// <param name="provenance">What is known of how the request reached the app, or <see langword="null"/>.</param>
    /// <param name="timestamp">
    /// When the request was made, or <see langword="null"/> for now, read from <see cref="TimeProvider.System"/>.
    /// Give it to make a request whose time is known, as a test and a request read back from storage do.
    /// </param>
    /// <returns>The request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="source"/> or <paramref name="disposition"/> is not a value of its type.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="windowId"/> is empty or only white space.</exception>
    public static RouterNavigationRequest FromUri(
        Uri uri,
        NavigationRequestSource source,
        RouteMetadata? metadata = null,
        RouterNavigationDisposition disposition = RouterNavigationDisposition.Auto,
        string? windowId = null,
        NavigationRequestProvenance? provenance = null,
        DateTimeOffset? timestamp = null)
    {
        ArgumentNullException.ThrowIfNull(uri);

        return Create(uri, null, metadata, source, disposition, windowId, provenance, timestamp);
    }

    /// <summary>
    /// Makes a request to navigate to a route.
    /// </summary>
    /// <param name="route">The route.</param>
    /// <param name="source">Where the request came from.</param>
    /// <param name="metadata">The metadata that travels with the route, or <see langword="null"/> for none.</param>
    /// <param name="disposition">How the destination relates to where the app is.</param>
    /// <param name="windowId">
    /// The id of the window the request is for, or <see langword="null"/> for the active window; otherwise not
    /// empty and not only white space.
    /// </param>
    /// <param name="provenance">What is known of how the request reached the app, or <see langword="null"/>.</param>
    /// <param name="timestamp">
    /// When the request was made, or <see langword="null"/> for now, read from <see cref="TimeProvider.System"/>.
    /// </param>
    /// <returns>The request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="route"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="source"/> or <paramref name="disposition"/> is not a value of its type.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="windowId"/> is empty or only white space.</exception>
    public static RouterNavigationRequest FromRoute(
        AppRoute route,
        NavigationRequestSource source,
        RouteMetadata? metadata = null,
        RouterNavigationDisposition disposition = RouterNavigationDisposition.Auto,
        string? windowId = null,
        NavigationRequestProvenance? provenance = null,
        DateTimeOffset? timestamp = null)
    {
        ArgumentNullException.ThrowIfNull(route);

        return Create(null, route, metadata, source, disposition, windowId, provenance, timestamp);
    }

    /// <summary>
    /// Makes a request to navigate to the route of a route request, with its metadata.
    /// </summary>
    /// <param name="routeRequest">The route and the metadata that travels with it.</param>
    /// <param name="source">Where the request came from.</param>
    /// <param name="disposition">How the destination relates to where the app is.</param>
    /// <param name="windowId">
    /// The id of the window the request is for, or <see langword="null"/> for the active window; otherwise not
    /// empty and not only white space.
    /// </param>
    /// <param name="provenance">What is known of how the request reached the app, or <see langword="null"/>.</param>
    /// <param name="timestamp">
    /// When the request was made, or <see langword="null"/> for now, read from <see cref="TimeProvider.System"/>.
    /// </param>
    /// <returns>
    /// The request, whose <see cref="Route"/> and <see cref="Metadata"/> are those of
    /// <paramref name="routeRequest"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="routeRequest"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="source"/> or <paramref name="disposition"/> is not a value of its type.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="windowId"/> is empty or only white space.</exception>
    public static RouterNavigationRequest FromRouteRequest(
        AppRouteRequest routeRequest,
        NavigationRequestSource source,
        RouterNavigationDisposition disposition = RouterNavigationDisposition.Auto,
        string? windowId = null,
        NavigationRequestProvenance? provenance = null,
        DateTimeOffset? timestamp = null)
    {
        ArgumentNullException.ThrowIfNull(routeRequest);

        return Create(
            null,
            routeRequest.Route,
            routeRequest.Metadata,
            source,
            disposition,
            windowId,
            provenance,
            timestamp);
    }

    /// <summary>
    /// Returns a request like this one that navigates to a URI, in place of the URI or the route of this one.
    /// </summary>
    /// <param name="uri">The URI, absolute or relative.</param>
    /// <returns>
    /// The new request, with every other part of this one, its metadata and its time included. This request is
    /// unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    public RouterNavigationRequest WithTarget(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        return new RouterNavigationRequest(
            uri, null, Metadata, Source, Disposition, WindowId, Provenance, Timestamp);
    }

    /// <summary>
    /// Returns a request like this one that navigates to a route, in place of the URI or the route of this one.
    /// </summary>
    /// <param name="route">The route.</param>
    /// <returns>
    /// The new request, with every other part of this one, its metadata and its time included. This request is
    /// unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="route"/> is <see langword="null"/>.</exception>
    public RouterNavigationRequest WithTarget(AppRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);

        return new RouterNavigationRequest(
            null, route, Metadata, Source, Disposition, WindowId, Provenance, Timestamp);
    }

    /// <summary>
    /// Returns a request like this one with other metadata.
    /// </summary>
    /// <param name="metadata">The metadata of the new request.</param>
    /// <returns>The new request, with every other part of this one. This request is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metadata"/> is <see langword="null"/>.</exception>
    public RouterNavigationRequest WithMetadata(RouteMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        return new RouterNavigationRequest(
            Uri, Route, metadata, Source, Disposition, WindowId, Provenance, Timestamp);
    }

    /// <summary>
    /// Returns a request like this one with another disposition.
    /// </summary>
    /// <param name="disposition">How the destination of the new request relates to where the app is.</param>
    /// <returns>The new request, with every other part of this one. This request is unchanged.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="disposition"/> is not a value of <see cref="RouterNavigationDisposition"/>.
    /// </exception>
    public RouterNavigationRequest WithDisposition(RouterNavigationDisposition disposition)
    {
        ThrowIfNotDefined(disposition, nameof(disposition));

        return new RouterNavigationRequest(
            Uri, Route, Metadata, Source, disposition, WindowId, Provenance, Timestamp);
    }

    /// <summary>
    /// Returns a request like this one for another window.
    /// </summary>
    /// <param name="windowId">
    /// The id of the window the new request is for, or <see langword="null"/> for the active window; otherwise not
    /// empty and not only white space.
    /// </param>
    /// <returns>The new request, with every other part of this one. This request is unchanged.</returns>
    /// <exception cref="ArgumentException"><paramref name="windowId"/> is empty or only white space.</exception>
    public RouterNavigationRequest WithWindowId(string? windowId)
    {
        ThrowIfBlank(windowId, nameof(windowId));

        return new RouterNavigationRequest(
            Uri, Route, Metadata, Source, Disposition, windowId, Provenance, Timestamp);
    }

    /// <summary>
    /// Determines whether this request is the same as another but for when each was made: whether every part but
    /// <see cref="Timestamp"/> is equal.
    /// </summary>
    /// <param name="other">The request to compare with.</param>
    /// <returns><see langword="true"/> when they are equivalent; otherwise <see langword="false"/>.</returns>
    public bool IsEquivalentTo(RouterNavigationRequest? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return Source == other.Source
            && Disposition == other.Disposition
            && string.Equals(WindowId, other.WindowId, StringComparison.Ordinal)
            && UriText.Same(Uri, other.Uri)
            && Equals(Route, other.Route)
            && Metadata.Equals(other.Metadata)
            && Equals(Provenance, other.Provenance);
    }

    /// <summary>
    /// Determines whether this request equals another: whether every part is equal, the time included.
    /// </summary>
    /// <param name="other">The request to compare with.</param>
    /// <returns><see langword="true"/> when the requests are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(RouterNavigationRequest? other)
    {
        return IsEquivalentTo(other) && Timestamp.Equals(other!.Timestamp);
    }

    /// <summary>
    /// Determines whether this request equals an object: whether it is a request with every part equal.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>
    /// <see langword="true"/> when the object is an equal request; otherwise <see langword="false"/>.
    /// </returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as RouterNavigationRequest);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(RouterNavigationRequest)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(EquivalenceHashCode(), Timestamp);
    }

    /// <summary>
    /// Determines whether two requests are equal, as <see cref="Equals(RouterNavigationRequest)"/> does; two that
    /// are both <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(RouterNavigationRequest? left, RouterNavigationRequest? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two requests are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(RouterNavigationRequest? left, RouterNavigationRequest? right)
    {
        return !(left == right);
    }

    // Every factory comes here, with exactly one of the URI and the route, so that the rest is checked in one order:
    // the source, the disposition, the window id.
    private static RouterNavigationRequest Create(
        Uri? uri,
        AppRoute? route,
        RouteMetadata? metadata,
        NavigationRequestSource source,
        RouterNavigationDisposition disposition,
        string? windowId,
        NavigationRequestProvenance? provenance,
        DateTimeOffset? timestamp)
    {
        ThrowIfNotDefined(source, nameof(source));
        ThrowIfNotDefined(disposition, nameof(disposition));
        ThrowIfBlank(windowId, nameof(windowId));

        return new RouterNavigationRequest(
            uri,
            route,
            metadata ?? RouteMetadata.Empty,
            source,
            disposition,
            windowId,
            provenance,
            timestamp ?? TimeProvider.System.GetUtcNow());
    }

    private int EquivalenceHashCode()
    {
        var hash = new HashCode();
        UriText.AddTo(ref hash, Uri);
        hash.Add(Route);
        hash.Add(Metadata);
        hash.Add(Source);
        hash.Add(Disposition);
        hash.Add(WindowId, StringComparer.Ordinal);
        hash.Add(Provenance);
        return hash.ToHashCode();
    }

    private static void ThrowIfNotDefined<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value,
                $"The value is not one of the values of {typeof(TEnum).Name}.");
        }
    }

    // The message does not contain the text.
    private static void ThrowIfBlank(string? text, string paramName)
    {
        if (text is not null && string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException(
                "The window id is empty or only white space. Pass null for the active window.",
                paramName);
        }
    }

    private sealed class Equivalence : IEqualityComparer<RouterNavigationRequest>
    {
        public bool Equals(RouterNavigationRequest? x, RouterNavigationRequest? y)
        {
            return x is null ? y is null : x.IsEquivalentTo(y);
        }

        public int GetHashCode(RouterNavigationRequest obj)
        {
            ArgumentNullException.ThrowIfNull(obj);

            return obj.EquivalenceHashCode();
        }
    }
}
