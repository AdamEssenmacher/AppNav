using AdamE.AppNav.Planning;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Back;

/// <summary>Plans one Back in the requested window, or the active window when none was specified.</summary>
/// <remarks>
/// The top modal gets the first chance through its content, then dismisses. With no modal the window root
/// gets the same traversal. A stack pops above its root. A branch host tries its selected branch before
/// returning to a distinct default. A split tries only its compact column. An exhausted compact secondary
/// clears the selection. An exhausted compact primary yields to the enclosing host.
/// </remarks>
public sealed class DefaultBackNavigator : IBackNavigator
{
    /// <summary>Plans one step without activating a window or changing the input state.</summary>
    /// <param name="context">The state and the details of this operation.</param>
    /// <param name="cancellationToken">A token checked before looking for the window.</param>
    /// <returns>A Back plan, or <see langword="null"/> for a missing window or an unhandled Back.</returns>
    /// <exception cref="ArgumentNullException">The context is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was already cancelled.</exception>
    public ValueTask<NavigationPlan?> CreatePlanAsync(
        BackPlanningContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        NavigationState state = context.CurrentState;
        WindowNode? window = context.WindowId is { } id ? state.FindWindow(id) : state.ActiveWindow;
        return ValueTask.FromResult(window is null ? null : Plan(state, window));
    }

    private static NavigationPlan? Plan(NavigationState state, WindowNode window)
    {
        if (window.TopModal is { } modal)
        {
            if (Step(modal.Content) is { } change)
            {
                ModalNode[] modals = window.Modals.ToArray();
                modals[^1] = modal.WithContent(change.Content);
                return Back(window.WithModals(modals), change.Reason);
            }

            return Back(window.PopModal(), "Dismiss modal");
        }

        return Step(window.Root) is { } root ? Back(window.WithRoot(root.Content), root.Reason) : null;

        NavigationPlan Back(WindowNode target, string reason) =>
            new(state.WithWindow(target), NavigationPlanKind.Back, contextualFallback: false, reason);
    }

    // State construction limits the path to 64 nodes. A null step gives the enclosing node its turn.
    private static (NavigationNode Content, string Reason)? Step(NavigationNode? node)
    {
        switch (node)
        {
            case StackNode stack when stack.Entries.Count > 1:
                return (stack.Pop(), "Pop stack");

            case BranchHostNode host:
                NavigationBranch selected = host.SelectedBranch;
                if (Step(selected.Content) is { } branch)
                {
                    return (host.WithBranch(selected.WithContent(branch.Content)), branch.Reason);
                }

                return host.DefaultBranchId is { } id && id != selected.Id
                    ? (host.WithSelectedBranch(id), "Select default branch")
                    : null;

            case SplitNode { CompactColumn: SplitColumn.Secondary } split:
                return Step(split.Secondary) is { } secondary
                    ? (split.WithSecondary(secondary.Content), secondary.Reason)
                    : (split.WithoutSecondary(), "Clear secondary column");

            case SplitNode split:
                return Step(split.Primary) is { } primary
                    ? (split.WithPrimary(primary.Content), primary.Reason)
                    : null;

            default:
                return null;
        }
    }
}
