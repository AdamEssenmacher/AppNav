using AdamE.AppNav.State;

namespace AdamE.AppNav.Planning;

// Lists the route entries of a window: those of its root and of its modals, a modal's own entry as well as those of
// its content, in every branch of a host and both columns of a split. These are the entries whose ids a state checks.
internal static class StateEntries
{
    public static void AddEntries(WindowNode window, List<RouteEntry> entries)
    {
        AddEntries(window.Root, entries);
        foreach (ModalNode modal in window.Modals)
        {
            entries.Add(modal.RouteEntry);
            AddEntries(modal.Content, entries);
        }
    }

    private static void AddEntries(NavigationNode? node, List<RouteEntry> entries)
    {
        switch (node)
        {
            case StackNode stack:
                entries.AddRange(stack.Entries);
                break;
            case BranchHostNode host:
                foreach (NavigationBranch branch in host.Branches)
                    AddEntries(branch.Content, entries);
                break;
            case SplitNode split:
                AddEntries(split.Primary, entries);
                AddEntries(split.Secondary, entries);
                break;
        }
    }
}
