namespace AdamE.AppNav.Planning;

/// <summary>
/// Declares, for one route type of a <see cref="BranchHostNavigationModel"/>, how a route of that type is shown: the
/// route it is shown under in its branch.
/// </summary>
/// <typeparam name="TRoute">The route type the recipe is for.</typeparam>
/// <remarks>
/// A recipe builder is given to the function passed to <c>Map</c> on a
/// <see cref="BranchHostNavigationModelBuilder"/>, and is of no use once that function has returned. It is not safe
/// to use from several threads at once.
/// </remarks>
public sealed class BranchHostRouteRecipeBuilder<TRoute>
    where TRoute : AppRoute
{
    internal BranchHostRouteRecipeBuilder()
    {
    }

    internal Func<TRoute, AppRoute>? Parent { get; private set; }

    /// <summary>
    /// Declares the route a route of this type is shown under: its parent, the entry below it in the stack of its
    /// branch when the route is shown in its declared shape.
    /// </summary>
    /// <param name="parent">
    /// A function that returns the parent of a route, as the catalog of a store for a product of that store. It
    /// returns a route the model maps to the same branch, and not <see langword="null"/>. It is called each time
    /// the model makes a stack that a route of this type is in, as the route that is asked for or as one that
    /// route is shown under, and can be called from several threads at once.
    /// </param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// A route with no parent is the root of its branch: the stack of its declared shape is the route alone. The
    /// stack of a route with a parent is the stack of the parent with the route on top, so a parent that has a
    /// parent of its own makes a stack of three. Whether the parent is one the model maps, and to the same branch,
    /// is found when an entry is made for it, not here, since the parent is not known until there is a route.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="parent"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A parent was already declared for this route type.</exception>
    public BranchHostRouteRecipeBuilder<TRoute> Under(Func<TRoute, AppRoute> parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (Parent is not null)
            throw new InvalidOperationException("A parent was already declared for this route type.");

        Parent = parent;
        return this;
    }
}
