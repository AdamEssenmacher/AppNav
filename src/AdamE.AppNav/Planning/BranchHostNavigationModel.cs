using System.Collections.Frozen;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

/// <summary>
/// A navigation model for routes that are shown in a branch host, such as tabs: the model declares the branches of
/// the host, and each route type has a recipe, which says which branch a route is shown in, how the id of its entry
/// is made, and which route it is shown under.
/// </summary>
/// <remarks>
/// <para>
/// A model is made with a <see cref="BranchHostNavigationModelBuilder"/>, and is immutable. It maps a route by its
/// exact type: <see cref="Maps"/> is <see langword="true"/> for a route whose type was mapped on the builder. A route
/// of a type derived from a mapped type is not mapped by that, only where its own type is mapped as well.
/// </para>
/// <para>
/// <b>The declared shape.</b> The declared shape of a route is a branch host with the branches the model declares,
/// in the order they were declared, each of which holds one stack. The branch the route is mapped to is the selected
/// one. Its stack is the route's ancestors, the root first, and the route last: a route whose recipe names no parent
/// is alone, and the stack of a route with a parent is the stack of the parent with the route on top. The stack of
/// every other branch is the root of that branch alone. The entry of the route carries the metadata the model is
/// given, and every other entry carries none.
/// </para>
/// <para>
/// <b>The roots of the branches.</b> The root of each branch is what the root function of the branch returns for the
/// route the model is asked to show, so that the roots can take what they need from that route. The function is
/// called for every branch, the one the route is mapped to as well, whose stack must begin with what it returns: the
/// root of the route's own stack, which is the route itself or its last ancestor, is asked with its
/// <see cref="object.Equals(object)"/> whether it is equal to it.
/// </para>
/// <para>
/// <b>The canonical state.</b> <see cref="CreateCanonicalState"/> shows the declared shape in a window: the one the
/// request names, or the active window when it names none. Where the id names no window of the current state, the
/// model adds a window under that id, after the others; where none is named and the state has no window, it adds one
/// under <see cref="WindowId"/>. Window ids are compared ordinally and case-sensitively, as a state compares them.
/// The root of that window is a branch host with the id <see cref="HostId"/>, and the window has no modals: whatever
/// else it showed is gone, what the other branches held included. Each stack has the id of its branch. The default
/// branch of the host is the one named on the builder, and the host has none where none was named. The window is the
/// active window of the state returned, and the other windows are kept as they are. The state depends on nothing
/// else of the current state, so equal arguments give equal states, as long as the functions of the model return the
/// same for the same arguments.
/// </para>
/// <para>
/// <b>Entry ids.</b> The id of each entry the model makes is what the function of its recipe returns for the route,
/// and for the id of the window where the function takes one. Ids are compared ordinally and case-sensitively, as a
/// state compares them. An id says which occurrence of a route an entry is, so a function returns the same id for
/// equal routes and different ids for routes that are not equal: an entry that the window showed under the same id,
/// for an equal route, is taken as the same occurrence, and is put in again with the metadata the model gives it.
/// The model refuses what breaks this, by throwing <see cref="InvalidOperationException"/>: an id that an entry of
/// the same window has for a route that is not equal, wherever in the window that entry is, an id that two of the
/// entries made for one state share, in one branch or in two, and an id that an entry of another window has, since
/// an id is used once in the whole state. A function that takes the window id can keep the ids of two windows apart.
/// Whether two routes are equal is asked of the route of the entry that is there, with its
/// <see cref="object.Equals(object)"/>, given the route of the entry that is made.
/// </para>
/// <para>
/// <b>Mistakes of a recipe or a branch.</b> Making a state throws <see cref="InvalidOperationException"/> when an
/// entry id function returns an id that is <see langword="null"/>, empty or only white space; when a parent function
/// returns a parent that is <see langword="null"/>, that the model does not map, or that is mapped to another branch
/// than the route; when more than 64 entries would be made for the stack of one route, as when recipes name each
/// other as parents in a circle; when a root function returns a root that is <see langword="null"/>, that the model
/// does not map, that is mapped to another branch, or whose recipe names a parent; and when the stack of the route
/// does not begin with the root of its branch. The messages of these exceptions contain no id and no part of a
/// route. An exception that a function of the model, or the <see cref="object.Equals(object)"/> of a route, throws
/// is not the model's: it propagates unchanged.
/// </para>
/// <para>
/// <b>Contextual changes.</b> Contextual changes are not built yet: <see cref="TryCreateContextualState"/> declines
/// every change by returning <see langword="null"/>, for any state.
/// </para>
/// <para>
/// <b>Threads.</b> A model holds nothing that changes, and is safe to share across threads and routers as far as its
/// functions are.
/// </para>
/// </remarks>
public sealed class BranchHostNavigationModel : INavigationModel
{
    private readonly BranchHostBranch[] _branches;
    private readonly string? _defaultBranchId;
    private readonly FrozenDictionary<Type, BranchHostRouteRecipe> _recipes;

    internal BranchHostNavigationModel(
        string windowId,
        string hostId,
        BranchHostBranch[] branches,
        string? defaultBranchId,
        FrozenDictionary<Type, BranchHostRouteRecipe> recipes)
    {
        WindowId = windowId;
        HostId = hostId;
        _branches = branches;
        _defaultBranchId = defaultBranchId;
        _recipes = recipes;
    }

    /// <summary>
    /// Gets the id of the window this model makes where the state has no window and the request names none.
    /// </summary>
    public string WindowId { get; }

    /// <summary>
    /// Gets the id of the branch host this model makes as the root of a window.
    /// </summary>
    public string HostId { get; }

    /// <summary>
    /// Returns whether this model shows a route: whether the exact type of the route was mapped on the builder.
    /// </summary>
    /// <param name="route">The route.</param>
    /// <returns>
    /// <see langword="true"/> when the type of the route is mapped; otherwise <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="route"/> is <see langword="null"/>.</exception>
    public bool Maps(AppRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        return _recipes.ContainsKey(route.GetType());
    }

    /// <summary>
    /// Returns the state in which a route is shown in its declared shape, as the root of a window, by the rules the
    /// remarks of this class give.
    /// </summary>
    /// <param name="currentState">The state the app is in.</param>
    /// <param name="route">The route to show, which this model maps.</param>
    /// <param name="metadata">The route metadata that travels with the route, which goes on its entry.</param>
    /// <param name="windowId">
    /// The id of the window the request names, or <see langword="null"/> for the active window.
    /// </param>
    /// <returns>
    /// The whole state, whose active window is the one the route is shown in, with the other windows of the current
    /// state as they were.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="currentState"/>, <paramref name="route"/> or <paramref name="metadata"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="windowId"/> is empty or only white space, or this model does not map
    /// <paramref name="route"/>; the exception's <see cref="ArgumentException.ParamName"/> is <c>windowId</c> or
    /// <c>route</c>. The arguments are checked in the order they are given, the route's mapping last.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A recipe or a branch made a mistake, or an entry id breaks the rules for ids, as the remarks of this class
    /// describe.
    /// </exception>
    public NavigationState CreateCanonicalState(
        NavigationState currentState,
        AppRoute route,
        RouteMetadata metadata,
        string? windowId)
    {
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(metadata);
        if (windowId is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(windowId);
        if (!_recipes.TryGetValue(route.GetType(), out BranchHostRouteRecipe? recipe))
            throw new ArgumentException(ModelEntries.NotMapped, nameof(route));

        string id = windowId ?? currentState.ActiveWindowId ?? WindowId;
        List<RouteEntry> stack = CreateStack(route, recipe, metadata, id);

        // Every entry the model makes: those of the route's stack, and the root of each other branch. They are
        // checked before a node is made of them, so that a mistake is refused in the model's own words.
        var made = new List<RouteEntry>(stack);
        var stacks = new List<RouteEntry>[_branches.Length];
        for (var i = 0; i < stacks.Length; i++)
        {
            AppRoute root = RootOf(i, route, out BranchHostRouteRecipe rootRecipe);
            List<RouteEntry> entries;
            if (i == recipe.Branch)
            {
                if (!stack[0].Route.Equals(root))
                {
                    throw new InvalidOperationException(
                        "The stack of a route does not begin with the root of its branch. The route with no " +
                        "parent that a route is shown under is the root its branch declares.");
                }

                entries = stack;
            }
            else
            {
                entries = [new RouteEntry(EntryIdOf(rootRecipe, root, id), root)];
                made.Add(entries[0]);
            }

            stacks[i] = entries;
        }

        ModelEntries.ThrowIfTwoShareAnId(made);
        ModelEntries.ThrowIfAnIdIsTaken(currentState, id, made);

        var branches = new NavigationBranch[stacks.Length];
        for (var i = 0; i < branches.Length; i++)
        {
            string branchId = _branches[i].Id;
            branches[i] = new NavigationBranch(branchId, new StackNode(branchId, stacks[i]));
        }

        var host = new BranchHostNode(HostId, branches, _branches[recipe.Branch].Id, _defaultBranchId);
        var window = new WindowNode(id, host);
        NavigationState state = currentState.FindWindow(id) is null
            ? currentState.AddWindow(window)
            : currentState.WithWindow(window);
        return state.WithActiveWindow(id);
    }

    /// <summary>
    /// Returns <see langword="null"/>: contextual changes are not built yet, so this model declines every one.
    /// </summary>
    /// <param name="currentState">The state the app is in.</param>
    /// <param name="route">The route to show, which this model maps.</param>
    /// <param name="metadata">The route metadata that travels with the route.</param>
    /// <param name="change">The change that is asked for.</param>
    /// <returns><see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="currentState"/>, <paramref name="route"/> or <paramref name="metadata"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="change"/> is not a value of <see cref="ContextualChange"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// This model does not map <paramref name="route"/>; the exception's
    /// <see cref="ArgumentException.ParamName"/> is <c>route</c>. The arguments are checked in the order they are
    /// given, the route's mapping last.
    /// </exception>
    public NavigationState? TryCreateContextualState(
        NavigationState currentState,
        AppRoute route,
        RouteMetadata metadata,
        ContextualChange change)
    {
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(metadata);
        if (!Enum.IsDefined(change))
        {
            throw new ArgumentOutOfRangeException(
                nameof(change), change, "The value is not one of the values of ContextualChange.");
        }

        if (!_recipes.ContainsKey(route.GetType()))
            throw new ArgumentException(ModelEntries.NotMapped, nameof(route));

        return null;
    }

    private static string EntryIdOf(BranchHostRouteRecipe recipe, AppRoute route, string windowId)
    {
        string entryId = recipe.EntryId(route, windowId);
        if (string.IsNullOrWhiteSpace(entryId))
            throw new InvalidOperationException(ModelEntries.BlankId);

        return entryId;
    }

    // The entries of the stack a route is shown in: its ancestors, the root first, and the route last, which alone
    // carries the metadata.
    private List<RouteEntry> CreateStack(
        AppRoute route,
        BranchHostRouteRecipe recipe,
        RouteMetadata metadata,
        string windowId)
    {
        var entries = new List<RouteEntry>();
        AppRoute current = route;
        BranchHostRouteRecipe currentRecipe = recipe;
        while (true)
        {
            if (entries.Count == ModelEntries.MaximumDepth)
                throw new InvalidOperationException(ModelEntries.TooDeep);

            string entryId = EntryIdOf(currentRecipe, current, windowId);
            entries.Add(new RouteEntry(entryId, current, entries.Count == 0 ? metadata : RouteMetadata.Empty));
            if (currentRecipe.Parent is null)
                break;

            current = currentRecipe.Parent(current) ?? throw new InvalidOperationException(ModelEntries.NoParent);
            if (!_recipes.TryGetValue(current.GetType(), out currentRecipe!))
                throw new InvalidOperationException(ModelEntries.UnmappedParent);

            if (currentRecipe.Branch != recipe.Branch)
            {
                throw new InvalidOperationException(
                    "The parent function of a recipe returned a route that is mapped to another branch. A route " +
                    "and the routes it is shown under are mapped to one branch.");
            }
        }

        entries.Reverse();
        return entries;
    }

    // The root of a branch for the route the model is asked to show, with its recipe.
    private AppRoute RootOf(int branch, AppRoute route, out BranchHostRouteRecipe recipe)
    {
        AppRoute root = _branches[branch].Root(route) ?? throw new InvalidOperationException(
            "The root function of a branch returned no route. Every branch has a root.");
        if (!_recipes.TryGetValue(root.GetType(), out recipe!))
        {
            throw new InvalidOperationException(
                "The root function of a branch returned a route that the model does not map. The root of a branch " +
                "is mapped to that branch on the builder.");
        }

        if (recipe.Branch != branch)
        {
            throw new InvalidOperationException(
                "The root function of a branch returned a route that is mapped to another branch. The root of a " +
                "branch is mapped to that branch on the builder.");
        }

        if (recipe.Parent is not null)
        {
            throw new InvalidOperationException(
                "The root function of a branch returned a route whose recipe names a parent. The root of a branch " +
                "is shown under no other route.");
        }

        return root;
    }
}
