using System.Collections.Frozen;
using AdamE.AppNav.Routing;

namespace AdamE.AppNav.Planning;

/// <summary>
/// Collects the branches of a <see cref="BranchHostNavigationModel"/> and the routes it shows, each with its recipe,
/// and builds the model.
/// </summary>
/// <remarks>
/// A branch is declared before a route is mapped to it, and before it is named the default branch. A builder is for
/// setting a model up on one thread: it is not safe to use from several threads at once. The model it builds is
/// immutable.
/// </remarks>
public sealed class BranchHostNavigationModelBuilder
{
    private readonly List<BranchHostBranch> _branches = [];
    private readonly Dictionary<Type, BranchHostRouteRecipe> _recipes = [];
    private readonly string _windowId;
    private readonly string _hostId;
    private string? _defaultBranchId;

    /// <summary>
    /// Initializes a builder for a model with the ids of its window and of its branch host.
    /// </summary>
    /// <param name="windowId">
    /// The id of the window the model makes where the state has no window and the request names none.
    /// </param>
    /// <param name="hostId">The id of the branch host the model makes as the root of a window.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="windowId"/> or <paramref name="hostId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="windowId"/> or <paramref name="hostId"/> is empty or only white space. The window id is
    /// checked first.
    /// </exception>
    public BranchHostNavigationModelBuilder(string windowId, string hostId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(windowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(hostId);

        _windowId = windowId;
        _hostId = hostId;
    }

    /// <summary>
    /// Declares a branch of the host, after those declared before it.
    /// </summary>
    /// <param name="branchId">
    /// The id of the branch, which is also the id of the stack the branch holds. Ids are compared ordinally and
    /// case-sensitively, and kept exactly as given.
    /// </param>
    /// <param name="root">
    /// A function that returns the root of the branch: the route at the bottom of its stack. It is given the route
    /// the model is asked to show, which can be a route of any branch, so that the root can take what it needs from
    /// that route, as the store of a product. It returns a route that is mapped to this branch with no parent, and
    /// not <see langword="null"/>. It is called each time the model makes a canonical state, and for a contextual
    /// change for a route that is mapped to this branch, unless the model declines the change for what the active
    /// window shows. It can be called from several threads at once.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="branchId"/> or <paramref name="root"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="branchId"/> is empty or only white space, or is the id of a branch that is already declared
    /// on this builder. The exception's <see cref="ArgumentException.ParamName"/> is <c>branchId</c>, and its
    /// message does not contain the id. The id is checked for <see langword="null"/> and white space first, then
    /// <paramref name="root"/> for <see langword="null"/>, then whether the id is already declared.
    /// </exception>
    public BranchHostNavigationModelBuilder Branch(string branchId, Func<AppRoute, AppRoute> root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(branchId);
        ArgumentNullException.ThrowIfNull(root);
        if (FindBranch(branchId) >= 0)
        {
            throw new ArgumentException(
                "A branch with this id is already declared on this builder. Ids are compared ordinally and " +
                "case-sensitively.",
                nameof(branchId));
        }

        _branches.Add(new BranchHostBranch(branchId, root));
        return this;
    }

    /// <summary>
    /// Names the default branch of the host: the branch a Back returns the host to when the selected branch has
    /// nothing left to go back from. A model for which none is named makes a host with no default branch.
    /// </summary>
    /// <param name="branchId">The id of a branch that is already declared on this builder.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="branchId"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="branchId"/> is empty or only white space, or is not the id of a branch declared on this
    /// builder. The message does not contain the id.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A default branch was already named on this builder. It is checked after the id.
    /// </exception>
    public BranchHostNavigationModelBuilder DefaultBranch(string branchId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(branchId);
        ThrowIfNotDeclared(branchId);
        if (_defaultBranchId is not null)
            throw new InvalidOperationException("A default branch was already named on this builder.");

        _defaultBranchId = branchId;
        return this;
    }

    /// <summary>
    /// Maps a route type to a branch: the model shows routes of exactly this type in that branch, each in an entry
    /// whose id the function makes from the route.
    /// </summary>
    /// <typeparam name="TRoute">
    /// The route type. A route is mapped by its exact type, so a type derived from this one is not mapped by this
    /// call.
    /// </typeparam>
    /// <param name="branchId">The id of the branch, which is already declared on this builder.</param>
    /// <param name="entryId">
    /// A function that returns the id of the entry that shows a route. It is called each time an entry is made for a
    /// route of this type, and can be called from several threads at once. The rules for the ids it returns are in
    /// the remarks of <see cref="BranchHostNavigationModel"/>.
    /// </param>
    /// <param name="configure">
    /// A function that declares the rest of the recipe, or <see langword="null"/> for a route that is the root of
    /// its branch.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="branchId"/> or <paramref name="entryId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="branchId"/> is empty or only white space, or is not the id of a branch declared on this
    /// builder, with the <see cref="ArgumentException.ParamName"/> <c>branchId</c>; or
    /// <typeparamref name="TRoute"/> is abstract, so no route is exactly of this type, or is already mapped on this
    /// builder, with the <see cref="ArgumentException.ParamName"/> <c>TRoute</c>. The checks are made in this
    /// order: the branch id for <see langword="null"/> and white space, <paramref name="entryId"/> for
    /// <see langword="null"/>, whether the branch is declared, whether the type is abstract, whether it is mapped.
    /// All are made before <paramref name="configure"/> is called. A <paramref name="configure"/> that maps
    /// <typeparamref name="TRoute"/> itself, on this builder, makes this call the second mapping: it throws the
    /// same exception once the function has returned.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="configure"/> returned after declaring
    /// <see cref="BranchHostRouteRecipeBuilder{TRoute}.PushesWithParent"/> without declaring a parent with
    /// <see cref="BranchHostRouteRecipeBuilder{TRoute}.Under"/>. This call then maps nothing.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="configure"/> throws, unchanged. This call then maps nothing. What
    /// <paramref name="configure"/> itself declared on this builder before it threw is another call's, and stays.
    /// So <typeparamref name="TRoute"/> can be mapped again, unless <paramref name="configure"/> mapped it itself.
    /// </exception>
    public BranchHostNavigationModelBuilder Map<TRoute>(
        string branchId,
        Func<TRoute, string> entryId,
        Action<BranchHostRouteRecipeBuilder<TRoute>>? configure)
        where TRoute : AppRoute
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(branchId);
        ArgumentNullException.ThrowIfNull(entryId);
        return Add(branchId, (route, _) => entryId((TRoute)route), configure);
    }

    /// <summary>
    /// Maps a route type that is the root of a branch: one that is shown under no other route. It is
    /// <see cref="Map{TRoute}(string, Func{TRoute, string}, Action{BranchHostRouteRecipeBuilder{TRoute}}?)"/> with
    /// no function to declare the rest of the recipe.
    /// </summary>
    /// <typeparam name="TRoute">The route type, mapped by its exact type.</typeparam>
    /// <param name="branchId">The id of the branch, which is already declared on this builder.</param>
    /// <param name="entryId">A function that returns the id of the entry that shows a route.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="branchId"/> or <paramref name="entryId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="branchId"/> is empty, only white space or not the id of a declared branch; or
    /// <typeparamref name="TRoute"/> is abstract or already mapped on this builder. The
    /// <see cref="ArgumentException.ParamName"/> is <c>branchId</c> or <c>TRoute</c>.
    /// </exception>
    public BranchHostNavigationModelBuilder Map<TRoute>(string branchId, Func<TRoute, string> entryId)
        where TRoute : AppRoute
    {
        return Map(branchId, entryId, null);
    }

    /// <summary>
    /// Maps a route type that is the root of a branch, with a function that makes the id of an entry from the route
    /// and the id of the window. It is
    /// <see cref="Map{TRoute}(string, Func{TRoute, string, string}, Action{BranchHostRouteRecipeBuilder{TRoute}}?)"/>
    /// with no function to declare the rest of the recipe.
    /// </summary>
    /// <typeparam name="TRoute">The route type, mapped by its exact type.</typeparam>
    /// <param name="branchId">The id of the branch, which is already declared on this builder.</param>
    /// <param name="entryId">
    /// A function that returns the id of the entry that shows a route in the window whose id it is given.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="branchId"/> or <paramref name="entryId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="branchId"/> is empty, only white space or not the id of a declared branch; or
    /// <typeparamref name="TRoute"/> is abstract or already mapped on this builder. The
    /// <see cref="ArgumentException.ParamName"/> is <c>branchId</c> or <c>TRoute</c>.
    /// </exception>
    public BranchHostNavigationModelBuilder Map<TRoute>(string branchId, Func<TRoute, string, string> entryId)
        where TRoute : AppRoute
    {
        return Map(branchId, entryId, null);
    }

    /// <summary>
    /// Maps a route type to a branch as
    /// <see cref="Map{TRoute}(string, Func{TRoute, string}, Action{BranchHostRouteRecipeBuilder{TRoute}}?)"/> does,
    /// with a function that makes the id of an entry from the route and the id of the window the entry is shown in,
    /// so that two windows can show the same route.
    /// </summary>
    /// <typeparam name="TRoute">The route type, mapped by its exact type.</typeparam>
    /// <param name="branchId">The id of the branch, which is already declared on this builder.</param>
    /// <param name="entryId">
    /// A function that returns the id of the entry that shows a route in the window whose id it is given. The window
    /// id is never <see langword="null"/>.
    /// </param>
    /// <param name="configure">
    /// A function that declares the rest of the recipe, or <see langword="null"/> for a route that is the root of
    /// its branch.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="branchId"/> or <paramref name="entryId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="branchId"/> is empty, only white space or not the id of a declared branch; or
    /// <typeparamref name="TRoute"/> is abstract or already mapped on this builder. The
    /// <see cref="ArgumentException.ParamName"/> is <c>branchId</c> or <c>TRoute</c>, and the checks are made in the
    /// order of the other overload, before <paramref name="configure"/> is called.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="configure"/> returned after declaring
    /// <see cref="BranchHostRouteRecipeBuilder{TRoute}.PushesWithParent"/> without declaring a parent with
    /// <see cref="BranchHostRouteRecipeBuilder{TRoute}.Under"/>. This call then maps nothing.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="configure"/> throws, unchanged. This call then maps nothing. What
    /// <paramref name="configure"/> itself declared on this builder before it threw is another call's, and stays.
    /// So <typeparamref name="TRoute"/> can be mapped again, unless <paramref name="configure"/> mapped it itself.
    /// </exception>
    public BranchHostNavigationModelBuilder Map<TRoute>(
        string branchId,
        Func<TRoute, string, string> entryId,
        Action<BranchHostRouteRecipeBuilder<TRoute>>? configure)
        where TRoute : AppRoute
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(branchId);
        ArgumentNullException.ThrowIfNull(entryId);
        return Add(branchId, (route, windowId) => entryId((TRoute)route, windowId), configure);
    }

    /// <summary>
    /// Builds the model from what has been declared so far.
    /// </summary>
    /// <returns>
    /// A new, immutable model. What is declared on this builder afterwards does not change it, and this method can
    /// be called again to build another model that includes it. A model with no mappings is valid and maps no
    /// route.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// No branch is declared on this builder. A branch host has at least one branch.
    /// </exception>
    public BranchHostNavigationModel Build()
    {
        if (_branches.Count == 0)
        {
            throw new InvalidOperationException(
                "No branch is declared on this builder. A branch host has at least one branch: declare one with " +
                "Branch.");
        }

        return new BranchHostNavigationModel(
            _windowId, _hostId, [.. _branches], _defaultBranchId, _recipes.ToFrozenDictionary());
    }

    private int FindBranch(string branchId)
    {
        for (var i = 0; i < _branches.Count; i++)
        {
            if (string.Equals(_branches[i].Id, branchId, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private int ThrowIfNotDeclared(string branchId)
    {
        int branch = FindBranch(branchId);
        if (branch < 0)
        {
            throw new ArgumentException(
                "No branch with this id is declared on this builder. A branch is declared, with Branch, before it " +
                "is named. Ids are compared ordinally and case-sensitively.",
                nameof(branchId));
        }

        return branch;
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

    private BranchHostNavigationModelBuilder Add<TRoute>(
        string branchId,
        Func<AppRoute, string, string> entryId,
        Action<BranchHostRouteRecipeBuilder<TRoute>>? configure)
        where TRoute : AppRoute
    {
        int branch = ThrowIfNotDeclared(branchId);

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
        var recipe = new BranchHostRouteRecipeBuilder<TRoute>();
        configure?.Invoke(recipe);

        // The function can have mapped the type itself, on this builder.
        ThrowIfMapped<TRoute>();
        Func<TRoute, AppRoute>? parent = recipe.Parent;
        if (recipe.IsPushedWithParent && parent is null)
        {
            throw new InvalidOperationException(
                "A recipe that declares PushesWithParent must declare the parent, with Under.");
        }

        Func<TRoute, string?>? slot = recipe.SlotFunction;
        _recipes.Add(
            typeof(TRoute),
            new BranchHostRouteRecipe
            {
                Branch = branch,
                EntryId = entryId,
                Parent = parent is null ? null : route => parent((TRoute)route),
                Slot = slot is null ? null : route => slot((TRoute)route),
                PushesWithParent = recipe.IsPushedWithParent,
            });
        return this;
    }
}
