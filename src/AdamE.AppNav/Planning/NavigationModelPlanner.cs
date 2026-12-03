using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

/// <summary>
/// The standard planner: plans a navigation from navigation models, by asking the model that shows the route for
/// the state the request's disposition calls for.
/// </summary>
/// <remarks>
/// <para>
/// <b>The models.</b> A planner is given its models in an order, and keeps them. The model that plans a route is the
/// first, in that order, whose <see cref="INavigationModel.Maps"/> is <see langword="true"/> for it; the models
/// after it are not asked. A route that no model maps cannot be planned: the planner throws
/// <see cref="InvalidOperationException"/>, whose message names the type of the route and nothing else of it.
/// </para>
/// <para>
/// <b>What is asked for.</b> The planner reads the destination from the
/// <see cref="NavigationPlanningContext.Route"/> and <see cref="NavigationPlanningContext.Metadata"/> of the
/// context, and how the navigation was asked for from its request. A request with the disposition
/// <see cref="RouterNavigationDisposition.Canonical"/> asks for the canonical state. One with
/// <see cref="RouterNavigationDisposition.Contextual"/> asks for the contextual state of
/// <see cref="ContextualChange.Push"/>, and one with <see cref="RouterNavigationDisposition.ReplaceCurrent"/> for
/// that of <see cref="ContextualChange.ReplaceTop"/>. A request with <see cref="RouterNavigationDisposition.Auto"/>
/// is taken by its source: as <see cref="RouterNavigationDisposition.Contextual"/> from
/// <see cref="NavigationRequestSource.InAppCommand"/> and <see cref="NavigationRequestSource.Test"/>, and as
/// <see cref="RouterNavigationDisposition.Canonical"/> from <see cref="NavigationRequestSource.Unknown"/>,
/// <see cref="NavigationRequestSource.AppLink"/>, <see cref="NavigationRequestSource.Push"/> and
/// <see cref="NavigationRequestSource.QrCode"/>. The source does not change a disposition that a request names:
/// the planner carries out a named disposition from any source. A router does not ask a planner for the requests
/// it makes itself, whose source is <see cref="NavigationRequestSource.HostReconciliation"/> or
/// <see cref="NavigationRequestSource.HostBack"/>, so the planner has no meaning for
/// <see cref="RouterNavigationDisposition.Auto"/> from those two sources: given such a request all the same, it
/// throws <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// <b>The canonical state.</b> The planner asks the model for
/// <see cref="INavigationModel.CreateCanonicalState"/> with the current state, the route, the metadata and the
/// window id of the request, which is <see langword="null"/> for the active window.
/// </para>
/// <para>
/// <b>A contextual state, and the fallback.</b> A contextual state is made where the app is, which is the active
/// window. So a request that names a window that is not the active window of the current state, its id compared
/// ordinally and case-sensitively, cannot be carried out contextually, and the model is not asked for a contextual
/// state. That holds also where the current state has no window. Otherwise the planner asks the model for
/// <see cref="INavigationModel.TryCreateContextualState"/>. Where the request names another window, and where the
/// model declines by returning <see langword="null"/>, the planner falls back: it asks the model for the canonical
/// state, as for a request that asked for it, and the plan is a contextual fallback.
/// </para>
/// <para>
/// <b>The plan.</b> The plan is of the kind <see cref="NavigationPlanKind.Navigate"/>, its target state is the
/// state the model returned, and it is a contextual fallback only as the paragraph above says. Its reason is one of
/// five fixed texts, which say which state the model was asked for and, for a fallback, why. The planner does not
/// look into the state a model returns, so it does not know what a contextual change did to the entries. A model
/// that returns no canonical state breaks its contract, and the planner throws
/// <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// <b>Exceptions and cancellation.</b> An exception a model throws is not the planner's: it propagates unchanged,
/// and fails the navigation. The planner looks at the token once, before it asks a model, and throws
/// <see cref="OperationCanceledException"/> where it is cancelled. It waits for nothing, so the task it returns is
/// always complete.
/// </para>
/// <para>
/// <b>Threads.</b> A planner holds nothing that changes, and is safe to share across threads and routers as far as
/// its models are.
/// </para>
/// </remarks>
public sealed class NavigationModelPlanner : IAppNavigationPlanner
{
    private const string PushedReason = "Contextual push";

    private const string ReplacedReason = "Contextual replacement";

    private const string CanonicalReason = "Canonical state";

    private const string OtherWindowReason =
        "Canonical state, because the request names a window that is not the active one";

    private const string DeclinedReason = "Canonical state, because the model declined the contextual change";

    private readonly INavigationModel[] _models;

    /// <summary>
    /// Initializes a planner with its models, in the order in which they are asked whether they show a route.
    /// </summary>
    /// <param name="models">
    /// The models, as separate arguments or as one array. The array is copied, so a change to it afterwards does
    /// not change the planner. A model that is given more than once is kept at each of its places, and plans from
    /// the first of them.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="models"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="models"/> has no models, or has a model that is <see langword="null"/>. The message gives
    /// the position of the first model that is <see langword="null"/>, counted from zero.
    /// </exception>
    public NavigationModelPlanner(params INavigationModel[] models)
    {
        ArgumentNullException.ThrowIfNull(models);

        INavigationModel[] copy = [.. models];
        if (copy.Length == 0)
        {
            throw new ArgumentException(
                "A planner needs at least one navigation model: with none it could plan no route.", nameof(models));
        }

        for (var i = 0; i < copy.Length; i++)
        {
            if (copy[i] is null)
                throw new ArgumentException($"The navigation model at position {i} is null.", nameof(models));
        }

        _models = copy;

        // A read-only view, so that a caller cannot cast Models back to the array and change the planner.
        Models = new ReadOnlyListView<INavigationModel>(copy);
    }

    /// <summary>
    /// Gets the models of this planner, in the order in which they are asked whether they show a route.
    /// </summary>
    public IReadOnlyList<INavigationModel> Models { get; }

    /// <summary>
    /// Plans a navigation from the model that shows its route, by the rules the remarks of this class give.
    /// </summary>
    /// <param name="context">What the planner is given: the request, the route it resolved to and the state.</param>
    /// <param name="cancellationToken">A token that is cancelled when the navigation is.</param>
    /// <returns>
    /// A completed task with the plan: of the kind <see cref="NavigationPlanKind.Navigate"/>, with the state the
    /// model returned.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is cancelled. It is checked after <paramref name="context"/>, and
    /// before a model is asked.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// No model of this planner maps the route; or the request has the disposition
    /// <see cref="RouterNavigationDisposition.Auto"/> and the source
    /// <see cref="NavigationRequestSource.HostReconciliation"/> or <see cref="NavigationRequestSource.HostBack"/>;
    /// or the model returned no canonical state. They are checked in this order.
    /// </exception>
    /// <exception cref="Exception">Any exception that a model throws, unchanged.</exception>
    public ValueTask<NavigationPlan> CreatePlanAsync(
        NavigationPlanningContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        AppRoute route = context.Route;
        INavigationModel model = ModelFor(route);
        RouterNavigationRequest request = context.Request;
        ContextualChange? change = ChangeAskedFor(request);

        NavigationState? target = null;
        string reason = CanonicalReason;
        if (change is { } asked)
        {
            // A contextual state is made where the app is, which is the active window.
            if (request.WindowId is { } windowId &&
                !string.Equals(windowId, context.CurrentState.ActiveWindowId, StringComparison.Ordinal))
            {
                reason = OtherWindowReason;
            }
            else
            {
                target = model.TryCreateContextualState(context.CurrentState, route, context.Metadata, asked);
                reason = target is null
                    ? DeclinedReason
                    : asked is ContextualChange.Push ? PushedReason : ReplacedReason;
            }
        }

        bool fallback = change is not null && target is null;
        target ??= model.CreateCanonicalState(context.CurrentState, route, context.Metadata, request.WindowId) ??
            throw new InvalidOperationException(
                "A navigation model returned no canonical state. A model that cannot make the canonical state of " +
                "a route it maps throws.");

        return ValueTask.FromResult(new NavigationPlan(target, NavigationPlanKind.Navigate, fallback, reason));
    }

    // The contextual change a request asks for, or null where it asks for the canonical state.
    private static ContextualChange? ChangeAskedFor(RouterNavigationRequest request)
    {
        switch (request.Disposition)
        {
            case RouterNavigationDisposition.Contextual:
                return ContextualChange.Push;
            case RouterNavigationDisposition.ReplaceCurrent:
                return ContextualChange.ReplaceTop;
            case RouterNavigationDisposition.Canonical:
                return null;
        }

        // Auto leaves the choice to the planner, which takes it by where the request came from.
        switch (request.Source)
        {
            case NavigationRequestSource.InAppCommand:
            case NavigationRequestSource.Test:
                return ContextualChange.Push;
            case NavigationRequestSource.HostReconciliation:
            case NavigationRequestSource.HostBack:
                throw new InvalidOperationException(
                    "A request that a router makes itself, for a reconciliation or a host Back, is not planned " +
                    "from a disposition: this planner cannot take its disposition Auto as one.");
            default:
                return null;
        }
    }

    private INavigationModel ModelFor(AppRoute route)
    {
        foreach (INavigationModel model in _models)
        {
            if (model.Maps(route))
                return model;
        }

        string type = RouteValueTypes.DisplayName(route.GetType());
        throw new InvalidOperationException(
            $"No navigation model of this planner maps the route type '{type}'. Map it on one of the models the " +
            "planner is given.");
    }
}
