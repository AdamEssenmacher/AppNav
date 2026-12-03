using System.Collections.Frozen;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

/// <summary>
/// A navigation model for routes that are shown in a branch host, such as tabs: the model declares the branches of
/// the host, and each route type has a recipe, which says which branch a route is shown in, how the id of its entry
/// is made, which route it is shown under, and how it is added to the stack of its branch.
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
/// route the model is asked to show, so that the roots can take what they need from that route. For a canonical
/// state the function is called for every branch, the one the route is mapped to as well, whose stack must begin
/// with what it returns: the root of the route's own stack, which is the route itself or its last ancestor, is
/// asked with its <see cref="object.Equals(object)"/> whether it is equal to it.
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
/// <b>Contextual changes.</b> <see cref="TryCreateContextualState"/> changes the host of the active window, where
/// that is a host of this model with no modal over it: the root of the window is a branch host whose id is
/// <see cref="HostId"/>, it has the branches the model declares, under their ids and in their order, each of which
/// holds a stack that has the id of the branch and whose every entry shows a route the model maps to that branch,
/// with no route that has no parent over the bottom entry, and the window has no modals. Anywhere else, and where
/// the current state has no window, it declines by returning <see langword="null"/>. What the other windows show
/// does not make it decline. The change is made in the branch
/// the route is mapped to, whichever branch is selected, and that branch is the selected one of the state returned.
/// The host keeps its id and its default branch, the window is still the active one, every other window is kept as
/// it is, and so is every branch but the one the route is mapped to and, for a replacement from another branch, the
/// one that was selected.
/// </para>
/// <para>
/// <b>Declining and throwing.</b> Declining is for a change that cannot be made where the app is, and a mistake of
/// a recipe or of a branch, or an entry id that breaks the rules for ids, throws
/// <see cref="InvalidOperationException"/>, as for a canonical state. A mistake is found only as far as the change
/// gets. The model first looks at what the active window shows, and declines without calling a function of the
/// model where that is not a host of its own. It then calls the root function of the route's branch, whose mistakes
/// throw, and declines where the stack does not begin with that root. Only then does it make the entries, and
/// their mistakes throw. It then puts them into the stack, calling the slot functions it needs for that, whose
/// exceptions propagate unchanged, and last it checks the ids of the entries it made. For a change, an id that an
/// entry of another branch of the host has is refused whatever route that entry shows, since a route is mapped to
/// one branch, and so is the id of the root of the route's branch where the root is not among the entries that are
/// added: the routes of those entries are not asked whether they are equal.
/// </para>
/// <para>
/// <b>The root a change needs.</b> A change is made only where the stack of the route's branch begins with the root
/// of that branch for the route: the root function of the branch is called with the route, and the route at the
/// bottom of the stack is asked with its <see cref="object.Equals(object)"/> whether it is equal to what the
/// function returns. Where it is not, the host was made for other roots, as for another store, and the model
/// declines. The function is called for that one branch only. A route with no parent that is among the entries
/// that are added, as the route or as a parent that comes along, is the root of the branch: it is asked in the same
/// way whether it is equal to what the function returned, and one that is not is a mistake.
/// </para>
/// <para>
/// <b>What is added.</b> The entry of the route is added, with the metadata the model is given. Where its recipe
/// says that its parent comes along, the entry of the parent is added with it, under it and with no metadata, and
/// under that the parent's own parent where its recipe says the same, and so on. Where the root of the branch is
/// among these entries, as a route with no parent that is asked for is itself, they become the whole stack,
/// whichever change was asked for and whatever the stack held. Otherwise, for
/// <see cref="ContextualChange.Push"/>, they are put into the stack together, in that order: in place of the lowest
/// entry over the root that has the id or the slot of one of them, with every entry above that one gone, or on top
/// where there is no such entry. An entry is found by its id or its slot, never by its route: a route that is in the
/// stack already under the id its recipe gives it is not added a second time, and an entry that shows an equal route
/// under another id is another occurrence, treated as any other entry is: it is gone where it has the slot of an entry
/// that is added and where it is above the entry whose place they take, and stays otherwise. For
/// <see cref="ContextualChange.ReplaceTop"/> in the selected branch the top entry is taken off first, unless it is
/// the root, which stays, and the entries are then put in the same way. Slots are compared ordinally and
/// case-sensitively, and an empty slot is a slot. The root of a branch has no slot: the slot function of its
/// recipe is not called.
/// </para>
/// <para>
/// <b>A change in another branch.</b> Where the route is mapped to a branch that is not the selected one, the
/// entries are put into the stack of its branch as for <see cref="ContextualChange.Push"/>, whichever change was
/// asked for, and that branch becomes the selected one. For <see cref="ContextualChange.ReplaceTop"/> the top entry
/// of the stack of the branch that was selected is taken off as well, unless it is the root of that branch.
/// </para>
/// <para>
/// <b>Threads.</b> A model holds nothing that changes, and is safe to share across threads and routers as far as its
/// functions are.
/// </para>
/// </remarks>
public sealed class BranchHostNavigationModel : INavigationModel
{
    private const string NotTheRoot =
        "The stack of a route does not begin with the root of its branch. The route with no parent that a route " +
        "is shown under is the root its branch declares.";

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
                    throw new InvalidOperationException(NotTheRoot);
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
    /// Returns the current state with a route added to the stack of its branch in the host of the active window, or
    /// put in place of the top of that stack, by the rules the remarks of this class give, or
    /// <see langword="null"/> where the model declines the change.
    /// </summary>
    /// <param name="currentState">The state the app is in.</param>
    /// <param name="route">The route to show, which this model maps.</param>
    /// <param name="metadata">The route metadata that travels with the route, which goes on its entry.</param>
    /// <param name="change">The change that is asked for.</param>
    /// <returns>
    /// The whole state, or <see langword="null"/> where the active window does not show a host of this model with
    /// no modal over it, where the current state has no window, and where the stack of the route's branch does not
    /// begin with the root of that branch for the route.
    /// </returns>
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
    /// <exception cref="InvalidOperationException">
    /// A recipe or a branch made a mistake, or an entry id breaks the rules for ids, as the remarks of this class
    /// describe.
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

        if (!_recipes.TryGetValue(route.GetType(), out BranchHostRouteRecipe? recipe))
            throw new ArgumentException(ModelEntries.NotMapped, nameof(route));

        // Where the app is, is the active window. A change is made only in a host of this model with no modal over
        // it.
        if (currentState.ActiveWindow is not { Root: BranchHostNode host, Modals.Count: 0 } window ||
            !string.Equals(host.Id, HostId, StringComparison.Ordinal) ||
            !IsOfThisModel(host))
        {
            return null;
        }

        // The stack of the route's branch begins with the root of that branch for the route, or the host was made
        // for other roots.
        var stack = (StackNode)host.Branches[recipe.Branch].Content;
        AppRoute bottom = stack.Entries[0].Route;
        AppRoute root = RootOf(recipe.Branch, route, out _);
        if (!bottom.Equals(root))
            return null;

        int selected = 0;
        while (!ReferenceEquals(host.Branches[selected], host.SelectedBranch))
            selected++;

        bool fromAnotherBranch = selected != recipe.Branch;
        List<RouteEntry> made = CreateAdded(route, recipe, metadata, window.Id, root, out bool fromTheRoot);
        List<RouteEntry> entries;
        if (fromTheRoot)
        {
            // The root of the branch is among the entries, as the route or as a parent that comes along: they are
            // the whole stack.
            entries = made;
        }
        else
        {
            entries = [.. stack.Entries];
            if (change is ContextualChange.ReplaceTop && !fromAnotherBranch && entries.Count > 1)
                entries.RemoveAt(entries.Count - 1);

            PutIn(entries, made);
        }

        // Only the entries that are made can break the rules for ids: those that are carried over are entries of
        // the current state, which keeps them.
        ModelEntries.ThrowIfTwoShareAnId(made);
        ThrowIfAnIdIsKept(host, recipe.Branch, fromTheRoot ? null : stack.Entries[0], made);
        ModelEntries.ThrowIfAnIdIsTaken(currentState, window.Id, made);

        BranchHostNode changed = host.WithBranch(host.Branches[recipe.Branch].WithContent(stack.WithEntries(entries)));
        if (fromAnotherBranch)
        {
            var left = (StackNode)host.SelectedBranch.Content;
            if (change is ContextualChange.ReplaceTop && left.Entries.Count > 1)
                changed = changed.WithBranch(host.SelectedBranch.WithContent(left.Pop()));

            changed = changed.WithSelectedBranch(_branches[recipe.Branch].Id);
        }

        return currentState.WithWindow(window.WithRoot(changed));
    }

    // An entry of another branch shows a route of that branch, and the root of the branch of the route shows a route
    // that none of the entries made shows when the root is not among them. So neither is the same occurrence as an
    // entry that is made, whatever the Equals of its route would say, and it is not asked.
    private static void ThrowIfAnIdIsKept(BranchHostNode host, int branch, RouteEntry? root, List<RouteEntry> made)
    {
        foreach (RouteEntry entry in made)
        {
            bool kept = root is not null && string.Equals(root.Id, entry.Id, StringComparison.Ordinal);
            for (var i = 0; !kept && i < host.Branches.Count; i++)
            {
                if (i == branch)
                    continue;

                foreach (RouteEntry shown in ((StackNode)host.Branches[i].Content).Entries)
                    kept |= string.Equals(shown.Id, entry.Id, StringComparison.Ordinal);
            }

            if (kept)
                throw new InvalidOperationException(ModelEntries.OtherRoute);
        }
    }

    // Whether a host has the shape this model makes: its branches, under their ids and in their order, each with a
    // stack that has the id of the branch and holds only routes the model maps to that branch, of which only the one
    // at the bottom can be a route with no parent.
    private bool IsOfThisModel(BranchHostNode host)
    {
        if (host.Branches.Count != _branches.Length)
            return false;

        for (var i = 0; i < _branches.Length; i++)
        {
            NavigationBranch branch = host.Branches[i];
            string id = _branches[i].Id;
            if (!string.Equals(branch.Id, id, StringComparison.Ordinal) ||
                branch.Content is not StackNode stack ||
                !string.Equals(stack.Id, id, StringComparison.Ordinal))
            {
                return false;
            }

            // A route with no parent is the root of its branch, so the model has it at the bottom of a stack only.
            for (var j = 0; j < stack.Entries.Count; j++)
            {
                if (!_recipes.TryGetValue(stack.Entries[j].Route.GetType(), out BranchHostRouteRecipe? recipe) ||
                    recipe.Branch != i ||
                    (j > 0 && recipe.Parent is null))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // The entries that are added to the stack of a branch for a route, the route last, which alone carries the
    // metadata: the route, under it its parent where its recipe says that the parent comes along, and so on. A
    // route with no parent that is among them is the root of the branch.
    private List<RouteEntry> CreateAdded(
        AppRoute route,
        BranchHostRouteRecipe recipe,
        RouteMetadata metadata,
        string windowId,
        AppRoute root,
        out bool fromTheRoot)
    {
        fromTheRoot = false;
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
            {
                if (!current.Equals(root))
                    throw new InvalidOperationException(NotTheRoot);

                fromTheRoot = true;
                break;
            }

            if (!currentRecipe.PushesWithParent)
                break;

            current = ParentOf(current, ref currentRecipe, recipe.Branch);
        }

        entries.Reverse();
        return entries;
    }

    // Puts the entries made for a route, none of which is the root, into the entries of a stack, together: in place
    // of the lowest entry over the root that has the id or the slot of one of them, with what was above that entry
    // gone, or on top where there is none.
    private void PutIn(List<RouteEntry> entries, List<RouteEntry> added)
    {
        int place = entries.Count;
        string?[]? slots = null;
        bool[]? asked = null;
        foreach (RouteEntry entry in added)
        {
            // Nothing over the root is below the place found, so no entry can lower it, and no slot is asked for.
            if (place == 1)
                break;

            AppRoute route = entry.Route;
            string? slot = _recipes[route.GetType()].Slot?.Invoke(route);

            // Only the entries below the lowest place found so far can lower it.
            for (var i = 1; i < place; i++)
            {
                RouteEntry existing = entries[i];
                if (!string.Equals(existing.Id, entry.Id, StringComparison.Ordinal))
                {
                    if (slot is null)
                        continue;

                    // The slot of an entry of the stack is asked for once, however many entries are added.
                    slots ??= new string?[entries.Count];
                    asked ??= new bool[entries.Count];
                    if (!asked[i])
                    {
                        AppRoute shown = existing.Route;
                        slots[i] = _recipes[shown.GetType()].Slot?.Invoke(shown);
                        asked[i] = true;
                    }

                    if (!string.Equals(slots[i], slot, StringComparison.Ordinal))
                        continue;
                }

                place = i;
                break;
            }
        }

        entries.RemoveRange(place, entries.Count - place);
        entries.AddRange(added);
    }

    // The parent of a route, which is mapped to the branch of the route it is shown under.
    private AppRoute ParentOf(AppRoute route, ref BranchHostRouteRecipe recipe, int branch)
    {
        AppRoute parent = recipe.Parent!(route) ?? throw new InvalidOperationException(ModelEntries.NoParent);
        if (!_recipes.TryGetValue(parent.GetType(), out recipe!))
            throw new InvalidOperationException(ModelEntries.UnmappedParent);

        if (recipe.Branch != branch)
        {
            throw new InvalidOperationException(
                "The parent function of a recipe returned a route that is mapped to another branch. A route " +
                "and the routes it is shown under are mapped to one branch.");
        }

        return parent;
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

            current = ParentOf(current, ref currentRecipe, recipe.Branch);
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
