namespace AdamE.AppNav.Planning;

// What a branch-host model keeps for one mapped route type. The functions take the route as the base type, since the
// model looks a recipe up by the exact type of a route and so knows the cast holds.
internal sealed class BranchHostRouteRecipe
{
    // The position of the branch the route is shown in, among the branches of the model.
    public required int Branch { get; init; }

    // How the id of the route's entry is made, from the route and the id of the window it is shown in.
    public required Func<AppRoute, string, string> EntryId { get; init; }

    // The route the route is shown under, when it has one.
    public Func<AppRoute, AppRoute>? Parent { get; init; }

    // The slot of the route, when the recipe declares one.
    public Func<AppRoute, string?>? Slot { get; init; }

    // Whether the parent of the route comes along when the route is added to the stack of its branch.
    public bool PushesWithParent { get; init; }
}
