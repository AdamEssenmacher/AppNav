namespace AdamE.AppNav.Planning;

/// <summary>
/// Declares, for one route type of a <see cref="BranchHostNavigationModel"/>, how a route of that type is shown: the
/// route it is shown under in its branch, and how it is added to the stack of its branch.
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

    internal Func<TRoute, string?>? SlotFunction { get; private set; }

    internal bool IsPushedWithParent { get; private set; }

    /// <summary>
    /// Declares the route a route of this type is shown under: its parent, the entry below it in the stack of its
    /// branch when the route is shown in its declared shape.
    /// </summary>
    /// <param name="parent">
    /// A function that returns the parent of a route, as the catalog of a store for a product of that store. It
    /// returns a route the model maps to the same branch, and not <see langword="null"/>. It is called each time
    /// the model needs the parent of a route of this type: for a declared shape that the route is in, and for a
    /// contextual change in which the parent comes along. It can be called from several threads at once.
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

    /// <summary>
    /// Declares the slot used to match a route of this type against entries already in the stack of its branch.
    /// </summary>
    /// <param name="slot">
    /// A function that returns the slot of a route, or <see langword="null"/> for a route that has none. It is
    /// called when the model needs the slot of a route of this type to make a contextual change, which is not for
    /// every change, and for one change at most once for each entry that is added and once for each entry of the
    /// stack. It can be called from several threads at once.
    /// </param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// The entries that are added take the place of the lowest entry over the root that has the id or the slot of
    /// one of them, with every entry above it gone, or are added on top where there is none. The root of a branch
    /// has no slot: where a route of this type is the root of its branch, this function is not called for it, and
    /// no entry takes its place by a slot. Slots are compared ordinally and case-sensitively. An empty string is a
    /// slot. A route with no slot can still match by id.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="slot"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A slot was already declared for this route type.</exception>
    public BranchHostRouteRecipeBuilder<TRoute> Slot(Func<TRoute, string?> slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (SlotFunction is not null)
            throw new InvalidOperationException("A slot was already declared for this route type.");

        SlotFunction = slot;
        return this;
    }

    /// <summary>
    /// Declares that the parent of a route of this type comes along when the route is added to the stack of its
    /// branch: the two are added together, the parent under the route.
    /// </summary>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// The recipe must declare the parent, with <see cref="Under"/>, before or after this call: a recipe that
    /// declares this and no parent is rejected when its function returns. Where the parent's own recipe declares
    /// this too, the parent of the parent comes along as well. Declaring this twice is the same as declaring it
    /// once.
    /// </remarks>
    public BranchHostRouteRecipeBuilder<TRoute> PushesWithParent()
    {
        IsPushedWithParent = true;
        return this;
    }
}
