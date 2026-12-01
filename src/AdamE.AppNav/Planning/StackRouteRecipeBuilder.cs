namespace AdamE.AppNav.Planning;

/// <summary>
/// Declares, for one route type of a <see cref="StackNavigationModel"/>, how a route of that type is shown: here,
/// the route it is shown under.
/// </summary>
/// <typeparam name="TRoute">The route type the recipe is for.</typeparam>
/// <remarks>
/// A recipe builder is given to the function passed to <c>Map</c> on a <see cref="StackNavigationModelBuilder"/>, and
/// is of no use once that function has returned. It is not safe to use from several threads at once.
/// </remarks>
public sealed class StackRouteRecipeBuilder<TRoute>
    where TRoute : AppRoute
{
    internal StackRouteRecipeBuilder()
    {
    }

    internal Func<TRoute, AppRoute>? Parent { get; private set; }

    /// <summary>
    /// Declares the route a route of this type is shown under: its parent, the entry below it in the stack when the
    /// route is shown in its declared shape.
    /// </summary>
    /// <param name="parent">
    /// A function that returns the parent of a route, as the hub of a game for a screen of that game. It returns a
    /// route the model maps, and not <see langword="null"/>. It is called each time the declared shape of a route of
    /// this type is made, and can be called from several threads at once.
    /// </param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// A route with no parent is a root: its declared shape is the route alone. The declared shape of a route with a
    /// parent is the declared shape of the parent with the route on top, so a parent that has a parent of its own
    /// makes a stack of three. Whether the parent is one the model maps is found when a declared shape is made, not
    /// here, since the parent is not known until there is a route.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="parent"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A parent was already declared for this route type.</exception>
    public StackRouteRecipeBuilder<TRoute> Under(Func<TRoute, AppRoute> parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (Parent is not null)
            throw new InvalidOperationException("A parent was already declared for this route type.");

        Parent = parent;
        return this;
    }
}
