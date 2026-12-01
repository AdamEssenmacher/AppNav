using System.Diagnostics.CodeAnalysis;
using AdamE.AppNav.Requests;

namespace AdamE.AppNav.Policies;

/// <summary>
/// What an <see cref="INavigationAccessEvaluator"/> decides about one request: that it is allowed, or that the
/// navigation is sent to another route instead, with the request kept for later or not.
/// </summary>
/// <remarks>
/// <para>
/// There are three decisions. <see cref="Allow"/> lets the request go on as it is. <see cref="Redirect"/> sends the
/// navigation to another route, such as the sign-in screen, and the request is dropped. <see cref="DeferAndRedirect"/>
/// does the same and first has the request kept in the store of the access gate, so that it can be replayed later,
/// as after the user has signed in. There is no decision that refuses a request: an evaluator refuses one by throwing,
/// which fails the navigation.
/// </para>
/// <para>
/// A decision that redirects names a route, and nothing else of a request: the access gate makes the request the
/// navigation goes on with as a copy of the one that was asked, so that its source, its time, its provenance and its
/// window stay. The decision can name the metadata that goes to the route, which is none unless it is given, since
/// the metadata of the request that was asked was meant for the screen that was asked for; and it can name a
/// disposition, in place of the one the request has.
/// </para>
/// <para>
/// A decision is a class, not a record, so there is no <see langword="with"/> expression to copy it. It is immutable,
/// and safe to share across threads as far as its route and the values of its metadata are. Decisions are compared by
/// reference: two decisions made from the same parts are different decisions, and <see cref="Allow"/> returns the same
/// one every time. Its <see cref="object.ToString"/> prints only the full name of its type, and the exceptions its
/// methods raise contain no part of a route or of metadata; the one for a disposition that is not a disposition gives
/// the number that was passed. Making a decision calls no code of the app.
/// </para>
/// </remarks>
public sealed class NavigationAccessDecision
{
    private static readonly NavigationAccessDecision Allowed = new(null, null, null, false);

    private NavigationAccessDecision(
        AppRoute? redirectRoute,
        RouteMetadata? redirectMetadata,
        RouterNavigationDisposition? redirectDisposition,
        bool defersRequest)
    {
        RedirectRoute = redirectRoute;
        RedirectMetadata = redirectMetadata;
        RedirectDisposition = redirectDisposition;
        DefersRequest = defersRequest;
    }

    /// <summary>
    /// Gets whether the request is allowed, and goes on as it is. When it is <see langword="false"/>, the navigation
    /// is sent to <see cref="RedirectRoute"/> with <see cref="RedirectMetadata"/>, neither of which is then
    /// <see langword="null"/>.
    /// </summary>
    [MemberNotNullWhen(false, nameof(RedirectRoute), nameof(RedirectMetadata))]
    public bool IsAllowed => RedirectRoute is null;

    /// <summary>
    /// Gets whether the request is kept in the store of the access gate before the navigation is sent elsewhere. It
    /// is <see langword="true"/> only for a decision made with <see cref="DeferAndRedirect"/>.
    /// </summary>
    public bool DefersRequest { get; }

    /// <summary>
    /// Gets the route the navigation is sent to, or <see langword="null"/> when the request is allowed.
    /// </summary>
    public AppRoute? RedirectRoute { get; }

    /// <summary>
    /// Gets the metadata that goes to <see cref="RedirectRoute"/>, which has no entries when none was given, or
    /// <see langword="null"/> when the request is allowed.
    /// </summary>
    public RouteMetadata? RedirectMetadata { get; }

    /// <summary>
    /// Gets the disposition the navigation goes on with, or <see langword="null"/> when it keeps the one the request
    /// has, as it does when none was given and when the request is allowed.
    /// </summary>
    public RouterNavigationDisposition? RedirectDisposition { get; }

    /// <summary>
    /// Returns the decision that allows a request: it goes on as it is.
    /// </summary>
    /// <returns>The decision, which is the same one every time.</returns>
    public static NavigationAccessDecision Allow()
    {
        return Allowed;
    }

    /// <summary>
    /// Returns a decision that sends the navigation to another route and drops the request.
    /// </summary>
    /// <param name="route">The route the navigation is sent to, such as the sign-in screen.</param>
    /// <param name="metadata">
    /// The metadata that goes to the route, or <see langword="null"/> for none. The metadata of the request that was
    /// asked does not go along.
    /// </param>
    /// <param name="disposition">
    /// The disposition the navigation goes on with, or <see langword="null"/> to keep the one the request has.
    /// </param>
    /// <returns>A new decision.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="route"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="disposition"/> is not <see langword="null"/> and not a value of
    /// <see cref="RouterNavigationDisposition"/>. The route is checked first.
    /// </exception>
    public static NavigationAccessDecision Redirect(
        AppRoute route,
        RouteMetadata? metadata = null,
        RouterNavigationDisposition? disposition = null)
    {
        return Create(route, metadata, disposition, false);
    }

    /// <summary>
    /// Returns a decision that has the request kept in the store of the access gate, to be replayed later, and sends
    /// the navigation to another route.
    /// </summary>
    /// <param name="route">The route the navigation is sent to, such as the sign-in screen.</param>
    /// <param name="metadata">
    /// The metadata that goes to the route, or <see langword="null"/> for none. The metadata of the request that was
    /// asked does not go along. The request handed to the store has its own, and what the store keeps of it is the
    /// store's to say.
    /// </param>
    /// <param name="disposition">
    /// The disposition the navigation goes on with, or <see langword="null"/> to keep the one the request has. The
    /// request handed to the store has its own.
    /// </param>
    /// <returns>A new decision.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="route"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="disposition"/> is not <see langword="null"/> and not a value of
    /// <see cref="RouterNavigationDisposition"/>. The route is checked first.
    /// </exception>
    public static NavigationAccessDecision DeferAndRedirect(
        AppRoute route,
        RouteMetadata? metadata = null,
        RouterNavigationDisposition? disposition = null)
    {
        return Create(route, metadata, disposition, true);
    }

    private static NavigationAccessDecision Create(
        AppRoute route,
        RouteMetadata? metadata,
        RouterNavigationDisposition? disposition,
        bool defersRequest)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (disposition is { } given && !Enum.IsDefined(given))
        {
            throw new ArgumentOutOfRangeException(
                nameof(disposition),
                given,
                "The value is not one of the values of RouterNavigationDisposition.");
        }

        return new NavigationAccessDecision(route, metadata ?? RouteMetadata.Empty, disposition, defersRequest);
    }
}
