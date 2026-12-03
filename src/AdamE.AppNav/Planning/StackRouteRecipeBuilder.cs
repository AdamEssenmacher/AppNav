namespace AdamE.AppNav.Planning;

/// <summary>
/// Declares, for one route type of a <see cref="StackNavigationModel"/>, how a route of that type is shown: the
/// route it is shown under, and how it is added to a stack.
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

    internal Func<TRoute, string?>? ScopeFunction { get; private set; }

    internal bool IsForAnyScope { get; private set; }

    internal Func<TRoute, string?>? SlotFunction { get; private set; }

    internal bool IsResettingStack { get; private set; }

    internal bool IsPushedWithParent { get; private set; }

    /// <summary>
    /// Declares the route a route of this type is shown under: its parent, the entry below it in the stack when the
    /// route is shown in its declared shape.
    /// </summary>
    /// <param name="parent">
    /// A function that returns the parent of a route, as the hub of a game for a screen of that game. It returns a
    /// route the model maps, and not <see langword="null"/>. It is called each time the declared shape of a route of
    /// this type is made, and each time the parent comes along when such a route is added to a stack, and can be
    /// called from several threads at once.
    /// </param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// A route with no parent is a root: its declared shape is the route alone. The declared shape of a route with a
    /// parent is the declared shape of the parent with the route on top, so a parent that has a parent of its own
    /// makes a stack of three. Whether the parent is one the model maps is found when an entry is made for it, for a
    /// declared shape or because it comes along, not here, since the parent is not known until there is a route.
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

    /// <summary>
    /// Declares the scope of a route of this type, such as the game a screen belongs to. A contextual change
    /// requires a matching stack scope unless this recipe declares <see cref="FromAnyScope"/>.
    /// </summary>
    /// <param name="scope">
    /// A function that returns the scope of a route, or <see langword="null"/> for a route that has none. It is
    /// called when the model needs the scope of a route of this type to decide a contextual change, which is not for
    /// every change, and can be called from several threads at once.
    /// </param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// The root route sets the scope of the stack. For a push or replacement, the model compares the incoming
    /// route's scope with the stack scope ordinally and case-sensitively. If the incoming recipe declares
    /// <see cref="FromAnyScope"/>, the model skips this comparison. The route's declared scope still sets the
    /// stack scope when it is the root. A route of a type that declares no scope has none, as one whose function
    /// returns <see langword="null"/> has none, and having no scope is a scope like any other: the routes that have
    /// none are in one scope together. An empty scope is a scope, and not the same as none. When no recipe declares
    /// a scope, the route and stack always pass the scope check.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A scope was already declared for this route type.</exception>
    public StackRouteRecipeBuilder<TRoute> Scope(Func<TRoute, string?> scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (ScopeFunction is not null)
            throw new InvalidOperationException("A scope was already declared for this route type.");

        ScopeFunction = scope;
        return this;
    }

    /// <summary>
    /// Declares that a contextual change for a route of this type is made whatever the scope of the stack, as for a
    /// help screen that can be shown over anything.
    /// </summary>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// The scope the recipe declares still counts where a route of this type is the root of a stack, as the scope of
    /// that stack. Declaring this twice is the same as declaring it once.
    /// </remarks>
    public StackRouteRecipeBuilder<TRoute> FromAnyScope()
    {
        IsForAnyScope = true;
        return this;
    }

    /// <summary>
    /// Declares the slot used to match a route of this type against entries already in the stack.
    /// </summary>
    /// <param name="slot">
    /// A function that returns the slot of a route, or <see langword="null"/> for a route that has none. It is
    /// called when the model needs the slot of a route of this type to make a contextual change, which is not for
    /// every change, and for one change at most once for each entry that is added and once for each entry of the
    /// stack. It can be called from several threads at once.
    /// </param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// When matching entries for <see cref="ContextualChange.ReplaceTop"/>, the model removes the top entry first.
    /// It then applies the same rule as for <see cref="ContextualChange.Push"/>. The lowest existing entry whose
    /// id or slot matches any incoming entry determines where the whole group goes. The group replaces that entry
    /// and all entries above it, or is appended when there is no match. A parent and child added together can share
    /// a slot.
    /// Slots are compared ordinally and case-sensitively. An empty string is a slot. A route with no slot can
    /// still match by id.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="slot"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A slot was already declared for this route type.</exception>
    public StackRouteRecipeBuilder<TRoute> Slot(Func<TRoute, string?> slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (SlotFunction is not null)
            throw new InvalidOperationException("A slot was already declared for this route type.");

        SlotFunction = slot;
        return this;
    }

    /// <summary>
    /// Declares that a contextual change for a route of this type gives the stack the declared shape of the route,
    /// so navigating to a home route with no parent leaves only home in the stack.
    /// </summary>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// The entries of the stack are then those of the declared shape, whatever the stack held and whichever change
    /// was asked for. It is still a contextual change: it is made only in a stack of the model, and only where the
    /// scope allows it. Declaring this twice is the same as declaring it once.
    /// </remarks>
    public StackRouteRecipeBuilder<TRoute> ResetsStack()
    {
        IsResettingStack = true;
        return this;
    }

    /// <summary>
    /// Declares that the parent of a route of this type comes along when the route is added to a stack: the two are
    /// added together, the parent under the route.
    /// </summary>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// The recipe must declare the parent, with <see cref="Under"/>, before or after this call: a recipe that
    /// declares this and no parent is rejected when its function returns. Where the parent's own recipe declares
    /// this too, the parent of the parent comes along as well. Declaring this twice is the same as declaring it
    /// once.
    /// </remarks>
    public StackRouteRecipeBuilder<TRoute> PushesWithParent()
    {
        IsPushedWithParent = true;
        return this;
    }
}
