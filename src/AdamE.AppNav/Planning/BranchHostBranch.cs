namespace AdamE.AppNav.Planning;

// A branch a branch-host model declares: its id, which is also the id of the stack it holds, and the function that
// returns its root for the route the model is asked for.
internal sealed record BranchHostBranch(string Id, Func<AppRoute, AppRoute> Root);
