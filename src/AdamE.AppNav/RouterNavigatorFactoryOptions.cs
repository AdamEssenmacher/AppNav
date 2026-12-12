using AdamE.AppNav.Back;
using AdamE.AppNav.Diagnostics;
using AdamE.AppNav.Policies;
using AdamE.AppNav.State;

namespace AdamE.AppNav;

/// <summary>
/// Configures a router at creation. The factory copies the lists in order and keeps their elements.
/// </summary>
public sealed class RouterNavigatorFactoryOptions
{
    /// <summary>
    /// Gets or initializes the state the first navigation starts from. The default is
    /// <see cref="NavigationState.Empty"/>. Creating the router neither presents this state nor records it in history.
    /// Call <see cref="IRouterNavigator.RefreshAsync"/> once the surface is ready to show it.
    /// </summary>
    public NavigationState InitialState { get; init; } = NavigationState.Empty;

    /// <summary>
    /// Gets or initializes the transformers called before resolution. The default is an empty list.
    /// </summary>
    public IReadOnlyList<INavigationRequestTransformer> RequestTransformers { get; init; } = [];

    /// <summary>
    /// Gets or initializes the policies called after resolution. The default is an empty list.
    /// </summary>
    public IReadOnlyList<INavigationRequestPolicy> RequestPolicies { get; init; } = [];

    /// <summary>Gets or initializes the navigator for Back. The default is a <see cref="DefaultBackNavigator"/>.</summary>
    public IBackNavigator BackNavigator { get; init; } = new DefaultBackNavigator();

    /// <summary>Gets or initializes the policies that check a Back plan in order. The default is an empty list.</summary>
    public IReadOnlyList<IBackPolicy> BackPolicies { get; init; } = [];

    /// <summary>
    /// Gets or initializes the route for a URI that matches no template. The default is
    /// <see langword="null"/>, which fails the navigation. An invalid value in a matched URI always fails.
    /// </summary>
    public AppRoute? FallbackRoute { get; init; }

    /// <summary>
    /// Gets or initializes the diagnostics to use. By default the router creates its own with safe redaction.
    /// </summary>
    public NavigationDiagnostics? Diagnostics { get; init; }

    /// <summary>
    /// Gets or initializes the maximum number of target changes per navigation across transformers and policies.
    /// The default is 16. Zero forbids redirects.
    /// </summary>
    public int MaxRedirects { get; init; } = 16;

    /// <summary>
    /// Gets or initializes the number of recent commits to keep. The default is 128. Zero disables history.
    /// </summary>
    public int MaxHistoryEntries { get; init; } = 128;
}
