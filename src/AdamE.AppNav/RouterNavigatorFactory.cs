using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;

namespace AdamE.AppNav;

/// <summary>
/// Creates an independent router for one navigation surface.
/// </summary>
public static class RouterNavigatorFactory
{
    /// <summary>
    /// Creates a router with its own operation queue, state and history. Creation runs no navigation.
    /// The router accepts presenter reports once subscription succeeds and until disposal begins.
    /// </summary>
    /// <param name="routes">The table for URI requests. An empty table suffices for typed routes.</param>
    /// <param name="planner">The planner for resolved requests.</param>
    /// <param name="presenter">The presenter dedicated to this router's surface.</param>
    /// <param name="options">The settings to use, or <see langword="null"/> for the defaults.</param>
    /// <returns>A router to dispose asynchronously when the host is finished with the surface.</returns>
    /// <exception cref="ArgumentNullException">
    /// A required argument, the initial state or a list of transformers or policies is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">A list contains a <see langword="null"/> element.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A redirect or history limit is negative.</exception>
    public static IRouterNavigator Create(
        RouteTable routes,
        IAppNavigationPlanner planner,
        INavigationPresenter presenter,
        RouterNavigatorFactoryOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(planner);
        ArgumentNullException.ThrowIfNull(presenter);
        options ??= new RouterNavigatorFactoryOptions();

        ArgumentNullException.ThrowIfNull(options.BackNavigator);
        ArgumentNullException.ThrowIfNull(options.BackPolicies);
        var backPolicies = options.BackPolicies.ToArray();
        if (Array.Exists(backPolicies, policy => policy is null))
            throw new ArgumentException("A Back policy cannot be null.", nameof(options));

        var resolver = new NavigationRequestResolver(routes, options.FallbackRoute);
        var pipeline = new NavigationRequestPipeline(
            resolver, options.RequestTransformers, options.RequestPolicies, options.MaxRedirects);
        var commits = new RouterCommitStore(options.InitialState, options.MaxHistoryEntries);
        var router = new RouterNavigator(planner, presenter, pipeline, options.BackNavigator, backPolicies,
            commits, options.Diagnostics ?? new NavigationDiagnostics());
        router.AttachPresenter();
        return router;
    }
}
