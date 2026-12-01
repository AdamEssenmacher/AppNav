using System.Collections.Frozen;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

/// <summary>
/// A navigation model for routes that are shown in one stack: each route type has a recipe, which says how the id of
/// the entry of a route is made, which route it is shown under, and how it is added to a stack.
/// </summary>
/// <remarks>
/// <para>
/// A model is made with a <see cref="StackNavigationModelBuilder"/>, and is immutable. It maps a route by its exact
/// type: <see cref="Maps"/> is <see langword="true"/> for a route whose type was mapped on the builder. A route of a
/// type derived from a mapped type is not mapped by that, only where its own type is mapped as well.
/// </para>
/// <para>
/// <b>The declared shape.</b> The declared shape of a route is one stack. A route whose recipe names no parent is a
/// root, and its stack is the route alone. The stack of a route with a parent is the stack of the parent with the
/// route on top, so the entries of a declared shape are the route's ancestors, the root first, and the route last.
/// The entry of the route carries the metadata the model is given, and the entries of its ancestors carry none.
/// </para>
/// <para>
/// <b>The canonical state.</b> <see cref="CreateCanonicalState"/> shows the declared shape in a window: the one the
/// request names, or the active window when it names none. Where the id names no window of the current state, the model
/// adds a window under that id, after the others; where none is named and the state has no window, it adds one under
/// <see cref="WindowId"/>. Window ids are compared ordinally and case-sensitively, as a state compares them. The root
/// of that window is a stack with the id <see cref="StackId"/> and the entries of the declared shape, and the window
/// has no modals: whatever else it showed is gone. The window is the active window of the state returned, and the other
/// windows are kept as they are. The state depends on nothing else of the current state, so equal arguments give equal
/// states, as long as the functions of the recipes return the same for the same arguments.
/// </para>
/// <para>
/// <b>Entry ids.</b> The id of each entry the model makes is what the function of its recipe returns for the route, and
/// for the id of the window where the function takes one. Ids are compared ordinally and case-sensitively, as a state
/// compares them. An id says which occurrence of a route an entry is, so a function returns the same id for equal
/// routes and different ids for routes that are not equal: an entry that the window showed under the same id, for an
/// equal route, is taken as the same occurrence, and is put in again with the metadata the model gives it. The model
/// refuses what breaks this, by throwing <see cref="InvalidOperationException"/>: an id that an entry of the same
/// window has for a route that is not equal, wherever in the window that entry is, an id that two of the entries made
/// for one route share, and an id that an entry of another window has, since an id is used once in the whole state. A
/// function that takes the window id can keep the ids of two windows apart. Whether two routes are equal is asked of
/// the route of the entry that is there, with its <see cref="object.Equals(object)"/>, given the route of the entry
/// that is made. An entry that is carried over into the state returned, the same entry, is not asked.
/// </para>
/// <para>
/// <b>Mistakes of a recipe.</b> Making the entries for a route throws <see cref="InvalidOperationException"/> when a
/// function returns an id that is <see langword="null"/>, empty or only white space, when a function returns a parent
/// that is <see langword="null"/> or that the model does not map, and when more than 64 entries would be made for one
/// route, as when recipes name each other as parents in a circle. The messages of these exceptions contain no id and no
/// part of a route. An exception that a function of a recipe, or the <see cref="object.Equals(object)"/> of a route,
/// throws is not the model's: it propagates unchanged.
/// </para>
/// <para>
/// <b>Contextual changes.</b> <see cref="TryCreateContextualState"/> changes the stack of the active window, where that
/// is a stack of this model with no modal over it: the root of the window is a stack whose id is <see cref="StackId"/>,
/// every entry of which shows a route the model maps, and the window has no modals. Anywhere else, and where the
/// current state has no window, it declines by returning <see langword="null"/>. The model also declines a change
/// when the scopes differ, unless the incoming recipe declares <c>FromAnyScope</c>. What the other windows show does
/// not make it decline. The state it returns is the current state with the entries of that stack changed:
/// the stack keeps its id, the window is still the active one,
/// and every other window is kept as it is. Declining is for a change that cannot be made where the app is. A mistake
/// of a recipe, and an entry id that breaks the rules for ids, throw for a contextual change as they do for a canonical
/// state.
/// </para>
/// <para>
/// <b>Scopes.</b> A recipe can declare the scope of a route: what the route belongs to. The scope of a stack is the
/// scope of the route of its root, as the recipe of that route declares it. A change is made only for a route whose
/// scope is the scope of the stack, compared ordinally and case-sensitively, unless the recipe of the route says that
/// it is shown from any scope. Having no scope is a scope like any other: a route whose recipe declares none, or whose
/// scope function returns <see langword="null"/>, has none, and the routes that have none are in one scope together. An
/// empty scope is a scope, and not the same as none. When no recipe declares a scope, the route and stack always
/// pass the scope check. The scope is asked of the root before a top that is the root is taken off, so a route
/// replaces a root only where its scope is that of the root, or where it is shown from any scope.
/// </para>
/// <para>
/// <b>What is added.</b> The entry of the route is added, with the metadata the model is given. Where the recipe of the
/// route says that its parent comes along, the entry of the parent is added with it, under it and with no metadata, and
/// under that the parent's own parent where its recipe says the same, and so on. For
/// <see cref="ContextualChange.Push"/> these entries are put into the stack together, in that order: in place of the
/// lowest entry of the stack that has the id or the slot of one of them, with every entry above that one gone, or on
/// top where no entry has either. So a route that is in the stack already is not added a second time: the stack goes
/// back to it, unless a lower entry has the id or the slot of one of the entries that are added, whose place they then
/// take. For <see cref="ContextualChange.ReplaceTop"/> the top entry is taken off first, also where it is the only one,
/// and the entries are then put in the same way. A recipe can declare the slot of a route; a route whose
/// recipe declares none, or whose slot function returns <see langword="null"/>, has none, and takes no entry's place by
/// a slot. Slots are compared ordinally and case-sensitively, and an empty slot is a slot.
/// </para>
/// <para>
/// <b>Resetting the stack.</b> Where the recipe of the route says that it resets the stack, the entries of the stack
/// become those of the declared shape of the route, whatever the stack held and whichever change was asked for. It is
/// still a contextual change: the model declines it where it would decline another.
/// </para>
/// <para>
/// <b>Threads.</b> A model holds nothing that changes, and is safe to share across threads and routers as far as the
/// functions of its recipes are.
/// </para>
/// </remarks>
public sealed class StackNavigationModel : INavigationModel
{
    // More entries than any declared shape has, and few enough that recipes that name each other in a circle are
    // found at once.
    private const int MaximumDepth = 64;

    private readonly FrozenDictionary<Type, StackRouteRecipe> _recipes;

    internal StackNavigationModel(string windowId, string stackId, FrozenDictionary<Type, StackRouteRecipe> recipes)
    {
        WindowId = windowId;
        StackId = stackId;
        _recipes = recipes;
    }

    /// <summary>
    /// Gets the id of the window this model makes where the state has no window and the request names none.
    /// </summary>
    public string WindowId { get; }

    /// <summary>
    /// Gets the id of the stack this model makes as the root of a window.
    /// </summary>
    public string StackId { get; }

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
    /// A recipe made a mistake, or an entry id breaks the rules for ids, as the remarks of this class describe.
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
        ThrowIfNotMapped(route);

        string id = windowId ?? currentState.ActiveWindowId ?? WindowId;
        List<RouteEntry> entries = CreateEntries(route, metadata, id, wholeShape: true);
        ThrowIfAnIdIsTaken(currentState, id, entries);

        var window = new WindowNode(id, new StackNode(StackId, entries));
        NavigationState state = currentState.FindWindow(id) is null
            ? currentState.AddWindow(window)
            : currentState.WithWindow(window);
        return state.WithActiveWindow(id);
    }

    /// <summary>
    /// Returns the current state with a route added to the stack of the active window, or put in place of its top,
    /// by the rules the remarks of this class give, or <see langword="null"/> where the model declines the change.
    /// </summary>
    /// <param name="currentState">The state the app is in.</param>
    /// <param name="route">The route to show, which this model maps.</param>
    /// <param name="metadata">The route metadata that travels with the route, which goes on its entry.</param>
    /// <param name="change">The change that is asked for.</param>
    /// <returns>
    /// The whole state, or <see langword="null"/> where the active window does not show a stack of this model with
    /// no modal over it, where the current state has no window, and where the scope of the stack does not allow the
    /// route.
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
    /// A recipe made a mistake, or an entry id breaks the rules for ids, as the remarks of this class describe.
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

        ThrowIfNotMapped(route);

        // Where the app is, is the active window. A change is made only in a stack of this model with no modal over
        // it: a stack with the id of the model's stack, every entry of which shows a route the model maps.
        if (currentState.ActiveWindow is not { Root: StackNode stack, Modals.Count: 0 } window ||
            !string.Equals(stack.Id, StackId, StringComparison.Ordinal))
        {
            return null;
        }

        foreach (RouteEntry shown in stack.Entries)
        {
            if (!_recipes.ContainsKey(shown.Route.GetType()))
                return null;
        }

        StackRouteRecipe recipe = _recipes[route.GetType()];
        if (!recipe.AnyScope)
        {
            AppRoute root = stack.Entries[0].Route;
            string? scopeOfTheStack = _recipes[root.GetType()].Scope?.Invoke(root);
            if (!string.Equals(scopeOfTheStack, recipe.Scope?.Invoke(route), StringComparison.Ordinal))
                return null;
        }

        // The entries that are made for the route, and the entries of the stack with them in it.
        List<RouteEntry> made;
        List<RouteEntry> entries;
        if (recipe.ResetsStack)
        {
            made = CreateEntries(route, metadata, window.Id, wholeShape: true);
            entries = made;
        }
        else
        {
            made = CreateEntries(route, metadata, window.Id, wholeShape: false);
            entries = [.. stack.Entries];
            if (change is ContextualChange.ReplaceTop)
                entries.RemoveAt(entries.Count - 1);

            PutIn(entries, made);
        }

        // Only the entries that are made can break the rules for ids: those that are carried over are entries of
        // the current state, which keeps them.
        ThrowIfAnIdIsTaken(currentState, window.Id, made);
        return currentState.WithWindow(window.WithRoot(stack.WithEntries(entries)));
    }

    // Puts the entries made for a route into the entries of a stack, together: in place of the lowest entry that has
    // the id or the slot of one of them, with what was above that entry gone, or on top where there is none.
    private void PutIn(List<RouteEntry> entries, List<RouteEntry> added)
    {
        int place = entries.Count;
        foreach (RouteEntry entry in added)
        {
            if (place == 0)
                break;

            AppRoute route = entry.Route;
            string? slot = _recipes[route.GetType()].Slot?.Invoke(route);

            // Only the entries below the lowest place found so far can lower it.
            for (var i = 0; i < place; i++)
            {
                RouteEntry existing = entries[i];
                if (!string.Equals(existing.Id, entry.Id, StringComparison.Ordinal))
                {
                    if (slot is null)
                        continue;

                    AppRoute shown = existing.Route;
                    string? slotOfTheEntry = _recipes[shown.GetType()].Slot?.Invoke(shown);
                    if (!string.Equals(slotOfTheEntry, slot, StringComparison.Ordinal))
                        continue;
                }

                place = i;
                break;
            }
        }

        entries.RemoveRange(place, entries.Count - place);
        entries.AddRange(added);
    }

    private void ThrowIfNotMapped(AppRoute route)
    {
        if (!_recipes.ContainsKey(route.GetType()))
        {
            throw new ArgumentException(
                "This model does not map the route. A model is asked for a state only for a route it maps.",
                nameof(route));
        }
    }

    // The entries a model makes for a route in a window, the route last, which alone carries the metadata. For the
    // whole declared shape they are the route's ancestors, the root first. Otherwise they are the entries that are
    // added to a stack: the route, under it its parent where its recipe says that the parent comes along, and so on.
    private List<RouteEntry> CreateEntries(AppRoute route, RouteMetadata metadata, string windowId, bool wholeShape)
    {
        var entries = new List<RouteEntry>();
        AppRoute current = route;
        StackRouteRecipe recipe = _recipes[route.GetType()];
        while (true)
        {
            if (entries.Count == MaximumDepth)
            {
                throw new InvalidOperationException(
                    "More than 64 entries would be made for a route. Recipes must not name each other as parents " +
                    "in a circle.");
            }

            string entryId = recipe.EntryId(current, windowId);
            if (string.IsNullOrWhiteSpace(entryId))
            {
                throw new InvalidOperationException(
                    "The entry id function of a recipe returned an id that is null, empty or only white space.");
            }

            entries.Add(new RouteEntry(entryId, current, entries.Count == 0 ? metadata : RouteMetadata.Empty));
            if (recipe.Parent is null || !(wholeShape || recipe.PushesWithParent))
                break;

            current = recipe.Parent(current) ?? throw new InvalidOperationException(
                "The parent function of a recipe returned no route. A route with no parent is mapped without one.");
            if (!_recipes.TryGetValue(current.GetType(), out recipe!))
            {
                throw new InvalidOperationException(
                    "The parent function of a recipe returned a route that the model does not map. Every parent " +
                    "is mapped on the builder.");
            }
        }

        entries.Reverse();
        for (var i = 1; i < entries.Count; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (string.Equals(entries[i].Id, entries[j].Id, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "Two entries made for a route were given the same id. The entry id function of a recipe " +
                        "returns different ids for routes that are not equal.");
                }
            }
        }

        return entries;
    }

    // An id says which occurrence of a route an entry is. An entry the window shows under one of the new ids is the
    // same occurrence only where its route is equal, and an entry of another window can never be: a state uses an id
    // once. The entries given are those the model made, which are few, so the work grows with the entries of the
    // state and not with their square.
    private static void ThrowIfAnIdIsTaken(NavigationState currentState, string windowId, List<RouteEntry> entries)
    {
        var shown = new List<RouteEntry>();
        foreach (WindowNode window in currentState.Windows)
        {
            bool sameWindow = string.Equals(window.Id, windowId, StringComparison.Ordinal);
            shown.Clear();
            StateEntries.AddEntries(window, shown);
            foreach (RouteEntry existing in shown)
            {
                foreach (RouteEntry entry in entries)
                {
                    if (!string.Equals(existing.Id, entry.Id, StringComparison.Ordinal))
                        continue;

                    if (!sameWindow)
                    {
                        throw new InvalidOperationException(
                            "An entry made for a route was given an id that an entry of another window has. An id " +
                            "is used once in the whole state: an entry id function that takes the id of the window " +
                            "can return a different id for each window.");
                    }

                    if (!existing.Route.Equals(entry.Route))
                    {
                        throw new InvalidOperationException(
                            "An entry made for a route was given an id that the window uses for another route. " +
                            "The entry id function of a recipe returns different ids for routes that are not " +
                            "equal.");
                    }
                }
            }
        }
    }
}
