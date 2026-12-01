using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

// The rules the models of the library keep for the entries they make, and the words they refuse a recipe with, so
// that the stack model and the branch-host model say the same of the same mistake.
internal static class ModelEntries
{
    // More entries than any declared shape has, and few enough that recipes that name each other in a circle are
    // found at once.
    public const int MaximumDepth = 64;

    public const string TooDeep =
        "A stack of more than 64 entries would be made for a route. Recipes must not name each other as parents " +
        "in a circle.";

    public const string BlankId =
        "The entry id function of a recipe returned an id that is null, empty or only white space.";

    public const string NoParent =
        "The parent function of a recipe returned no route. A route with no parent is mapped without one.";

    public const string UnmappedParent =
        "The parent function of a recipe returned a route that the model does not map. Every parent is mapped on " +
        "the builder.";

    public const string NotMapped =
        "This model does not map the route. A model is asked for a state only for a route it maps.";

    // Two of the entries a model makes for one route cannot be the same occurrence.
    public static void ThrowIfTwoShareAnId(List<RouteEntry> entries)
    {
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
    }

    // An id says which occurrence of a route an entry is. An entry the window shows under one of the new ids is the
    // same occurrence only where its route is equal, and an entry of another window can never be: a state uses an id
    // once. The entries given are those the model made, which are few, so the work grows with the entries of the
    // state and not with their square.
    public static void ThrowIfAnIdIsTaken(NavigationState currentState, string windowId, List<RouteEntry> entries)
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
