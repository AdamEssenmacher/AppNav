namespace AdamE.AppNav.Planning;

// What a stack model keeps for one mapped route type: how the id of its entry is made, from the route and the id of
// the window it is shown in, and the route it is shown under, when it has one. The functions take the route as the
// base type, since the model looks a recipe up by the exact type of a route and so knows the cast holds.
internal sealed class StackRouteRecipe(Func<AppRoute, string, string> entryId, Func<AppRoute, AppRoute>? parent)
{
    public Func<AppRoute, string, string> EntryId { get; } = entryId;

    public Func<AppRoute, AppRoute>? Parent { get; } = parent;
}
