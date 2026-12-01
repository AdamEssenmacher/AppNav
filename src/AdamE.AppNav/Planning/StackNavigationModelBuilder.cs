using System.Collections.Frozen;
using AdamE.AppNav.Routing;

namespace AdamE.AppNav.Planning;

/// <summary>
/// Collects the routes a <see cref="StackNavigationModel"/> shows, each with its recipe, and builds the model.
/// </summary>
/// <remarks>
/// A builder is for setting a model up on one thread: it is not safe to use from several threads at once.
/// The model it builds is immutable.
/// </remarks>
public sealed class StackNavigationModelBuilder
{
    private readonly Dictionary<Type, StackRouteRecipe> _recipes = [];
    private readonly string _windowId;
    private readonly string _stackId;

    /// <summary>
    /// Initializes a builder for a model with the ids of its window and of its stack.
    /// </summary>
    /// <param name="windowId">
    /// The id of the window the model makes where the state has no window and the request names none.
    /// </param>
    /// <param name="stackId">The id of the stack the model makes as the root of a window.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="windowId"/> or <paramref name="stackId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="windowId"/> or <paramref name="stackId"/> is empty or only white space. The window id is
    /// checked first.
    /// </exception>
    public StackNavigationModelBuilder(string windowId, string stackId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(windowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(stackId);

        _windowId = windowId;
        _stackId = stackId;
    }

    /// <summary>
    /// Maps a route type: the model shows routes of exactly this type, each in an entry whose id the function makes
    /// from the route.
    /// </summary>
    /// <typeparam name="TRoute">
    /// The route type. A route is mapped by its exact type, so a type derived from this one is not mapped by this
    /// call.
    /// </typeparam>
    /// <param name="entryId">
    /// A function that returns the id of the entry that shows a route. It is called each time an entry is made for a
    /// route of this type, and can be called from several threads at once. The rules for the ids it returns are in
    /// the remarks of <see cref="StackNavigationModel"/>.
    /// </param>
    /// <param name="configure">
    /// A function that declares the rest of the recipe, or <see langword="null"/> for a route that is a root.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entryId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <typeparamref name="TRoute"/> is abstract, so no route is exactly of this type, or it is already mapped on
    /// this builder. The exception's <see cref="ArgumentException.ParamName"/> is <c>TRoute</c>. The checks are made
    /// in this order, after the one for <paramref name="entryId"/> and before <paramref name="configure"/> is called.
    /// A <paramref name="configure"/> that maps <typeparamref name="TRoute"/> itself, on this builder, makes this
    /// call the second mapping: it throws the same exception once the function has returned.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="configure"/> returned after declaring
    /// <see cref="StackRouteRecipeBuilder{TRoute}.PushesWithParent"/> without declaring a parent with
    /// <see cref="StackRouteRecipeBuilder{TRoute}.Under"/>.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="configure"/> throws, unchanged. This call then maps nothing. A mapping that
    /// <paramref name="configure"/> itself made on this builder before it threw is another call's, and stays. So
    /// <typeparamref name="TRoute"/> can be mapped again, unless <paramref name="configure"/> mapped it itself.
    /// </exception>
    public StackNavigationModelBuilder Map<TRoute>(
        Func<TRoute, string> entryId,
        Action<StackRouteRecipeBuilder<TRoute>>? configure)
        where TRoute : AppRoute
    {
        ArgumentNullException.ThrowIfNull(entryId);
        return Add((route, _) => entryId((TRoute)route), configure);
    }

    /// <summary>
    /// Maps a route type that is a root: one that is shown under no other route. It is
    /// <see cref="Map{TRoute}(Func{TRoute, string}, Action{StackRouteRecipeBuilder{TRoute}}?)"/> with no function to
    /// declare the rest of the recipe.
    /// </summary>
    /// <typeparam name="TRoute">The route type, mapped by its exact type.</typeparam>
    /// <param name="entryId">A function that returns the id of the entry that shows a route.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entryId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <typeparamref name="TRoute"/> is abstract or already mapped on this builder; the exception's
    /// <see cref="ArgumentException.ParamName"/> is <c>TRoute</c>.
    /// </exception>
    public StackNavigationModelBuilder Map<TRoute>(Func<TRoute, string> entryId)
        where TRoute : AppRoute
    {
        return Map(entryId, null);
    }

    /// <summary>
    /// Maps a route type that is a root, with a function that makes the id of an entry from the route and the id of
    /// the window. It is
    /// <see cref="Map{TRoute}(Func{TRoute, string, string}, Action{StackRouteRecipeBuilder{TRoute}}?)"/> with no
    /// function to declare the rest of the recipe.
    /// </summary>
    /// <typeparam name="TRoute">The route type, mapped by its exact type.</typeparam>
    /// <param name="entryId">
    /// A function that returns the id of the entry that shows a route in the window whose id it is given.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entryId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <typeparamref name="TRoute"/> is abstract or already mapped on this builder; the exception's
    /// <see cref="ArgumentException.ParamName"/> is <c>TRoute</c>.
    /// </exception>
    public StackNavigationModelBuilder Map<TRoute>(Func<TRoute, string, string> entryId)
        where TRoute : AppRoute
    {
        return Map(entryId, null);
    }

    /// <summary>
    /// Maps a route type as <see cref="Map{TRoute}(Func{TRoute, string}, Action{StackRouteRecipeBuilder{TRoute}}?)"/>
    /// does, with a function that makes the id of an entry from the route and the id of the window the entry is
    /// shown in, so that two windows can show the same route.
    /// </summary>
    /// <typeparam name="TRoute">The route type, mapped by its exact type.</typeparam>
    /// <param name="entryId">
    /// A function that returns the id of the entry that shows a route in the window whose id it is given. The window
    /// id is never <see langword="null"/>.
    /// </param>
    /// <param name="configure">
    /// A function that declares the rest of the recipe, or <see langword="null"/> for a route that is a root.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entryId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <typeparamref name="TRoute"/> is abstract or already mapped on this builder, as for the other overload.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="configure"/> returned after declaring
    /// <see cref="StackRouteRecipeBuilder{TRoute}.PushesWithParent"/> without declaring a parent with
    /// <see cref="StackRouteRecipeBuilder{TRoute}.Under"/>.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="configure"/> throws, unchanged. This call then maps nothing. A mapping that
    /// <paramref name="configure"/> itself made on this builder before it threw is another call's, and stays. So
    /// <typeparamref name="TRoute"/> can be mapped again, unless <paramref name="configure"/> mapped it itself.
    /// </exception>
    public StackNavigationModelBuilder Map<TRoute>(
        Func<TRoute, string, string> entryId,
        Action<StackRouteRecipeBuilder<TRoute>>? configure)
        where TRoute : AppRoute
    {
        ArgumentNullException.ThrowIfNull(entryId);
        return Add((route, windowId) => entryId((TRoute)route, windowId), configure);
    }

    /// <summary>
    /// Builds the model from what has been mapped so far.
    /// </summary>
    /// <returns>
    /// A new, immutable model. Mappings made on this builder afterwards do not change it, and this method can be
    /// called again to build another model that includes them. A model with no mappings is valid and maps no route.
    /// </returns>
    public StackNavigationModel Build()
    {
        return new StackNavigationModel(_windowId, _stackId, _recipes.ToFrozenDictionary());
    }

    private void ThrowIfMapped<TRoute>()
        where TRoute : AppRoute
    {
        if (_recipes.ContainsKey(typeof(TRoute)))
        {
            throw new ArgumentException(
                $"The route type '{RouteValueTypes.DisplayName(typeof(TRoute))}' is already mapped on this builder.",
                nameof(TRoute));
        }
    }

    private StackNavigationModelBuilder Add<TRoute>(
        Func<AppRoute, string, string> entryId,
        Action<StackRouteRecipeBuilder<TRoute>>? configure)
        where TRoute : AppRoute
    {
        // A model looks a route up by its exact type, which is never abstract, so a recipe for an abstract type could
        // never be used.
        if (typeof(TRoute).IsAbstract)
        {
            throw new ArgumentException(
                $"The route type '{RouteValueTypes.DisplayName(typeof(TRoute))}' is abstract, so it cannot be " +
                "mapped: a model shows a route by the recipe of its exact type. Map each concrete route type.",
                nameof(TRoute));
        }

        ThrowIfMapped<TRoute>();

        // The recipe is added only once the function has declared everything, so that a call that fails part way
        // adds nothing itself.
        var recipe = new StackRouteRecipeBuilder<TRoute>();
        configure?.Invoke(recipe);

        // The function can have mapped the type itself, on this builder.
        ThrowIfMapped<TRoute>();
        Func<TRoute, AppRoute>? parent = recipe.Parent;
        if (recipe.IsPushedWithParent && parent is null)
        {
            throw new InvalidOperationException(
                "A recipe that declares PushesWithParent must declare the parent, with Under.");
        }

        Func<TRoute, string?>? scope = recipe.ScopeFunction;
        Func<TRoute, string?>? slot = recipe.SlotFunction;
        _recipes.Add(
            typeof(TRoute),
            new StackRouteRecipe
            {
                EntryId = entryId,
                Parent = parent is null ? null : route => parent((TRoute)route),
                Scope = scope is null ? null : route => scope((TRoute)route),
                AnyScope = recipe.IsForAnyScope,
                Slot = slot is null ? null : route => slot((TRoute)route),
                ResetsStack = recipe.IsResettingStack,
                PushesWithParent = recipe.IsPushedWithParent,
            });
        return this;
    }
}
