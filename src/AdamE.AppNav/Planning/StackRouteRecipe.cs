namespace AdamE.AppNav.Planning;

// What a stack model keeps for one mapped route type. The functions take the route as the base type, since the model
// looks a recipe up by the exact type of a route and so knows the cast holds.
internal sealed class StackRouteRecipe
{
    // How the id of the route's entry is made, from the route and the id of the window it is shown in.
    public required Func<AppRoute, string, string> EntryId { get; init; }

    // The route the route is shown under, when it has one.
    public Func<AppRoute, AppRoute>? Parent { get; init; }

    // The scope of the route, when the recipe declares one. A route of a recipe that declares none has no scope.
    public Func<AppRoute, string?>? Scope { get; init; }

    // Whether a contextual change for the route is made whatever the scope of the stack.
    public bool AnyScope { get; init; }

    // The slot of the route, when the recipe declares one.
    public Func<AppRoute, string?>? Slot { get; init; }

    // Whether a contextual change for the route gives the stack the declared shape of the route.
    public bool ResetsStack { get; init; }

    // Whether the parent of the route comes along when the route is added to a stack.
    public bool PushesWithParent { get; init; }
}
