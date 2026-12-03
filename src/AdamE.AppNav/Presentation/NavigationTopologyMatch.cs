using AdamE.AppNav.State;

namespace AdamE.AppNav.Presentation;

/// <summary>
/// A state that has the shape of a <see cref="NavigationTopology"/>, within what a presenter supports, taken apart
/// into the parts of that shape: the window, the stack that is its root, and the modal over it, where there is one.
/// </summary>
/// <remarks>
/// A match is made by <see cref="NavigationTopology.Match"/>. Its parts are those of the state that was matched,
/// the same ones. It is immutable, and safe to share across threads as far as its parts are. It is compared by
/// reference.
/// </remarks>
public sealed class NavigationTopologyMatch
{
    internal NavigationTopologyMatch(WindowNode window, StackNode stack, ModalNode? modal, string? modalOwnerEntryId)
    {
        Window = window;
        Stack = stack;
        Modal = modal;
        ModalOwnerEntryId = modalOwnerEntryId;
    }

    /// <summary>
    /// Gets the window of the state, which is the window the topology declares.
    /// </summary>
    public WindowNode Window { get; }

    /// <summary>
    /// Gets the stack that is the root of the window, which is the stack the topology declares.
    /// </summary>
    public StackNode Stack { get; }

    /// <summary>
    /// Gets the modal over the stack, or <see langword="null"/> where the window shows none.
    /// </summary>
    public ModalNode? Modal { get; }

    /// <summary>
    /// Gets the id of the stack entry the modal belongs to, which is the id of the top entry of the stack, for a
    /// modal whose placement is <see cref="NavigationModalPlacement.OverOwnerEntry"/>; otherwise
    /// <see langword="null"/>.
    /// </summary>
    public string? ModalOwnerEntryId { get; }
}
