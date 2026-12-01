namespace AdamE.AppNav.State;

/// <summary>
/// The navigation state: where the app is, as its windows, each with its root and its modals, and which window is
/// the active one. It holds no pages, controls or view models.
/// </summary>
/// <remarks>
/// <para>
/// A state is valid from the moment it exists, because a state that breaks a rule cannot be made: the constructor
/// throws. The ids of its windows are distinct. When it has windows, exactly one of them is the active window, so
/// <see cref="ActiveWindow"/> is <see langword="null"/> only for a state with no windows. And the id of every route
/// entry is used once in the whole state: across its windows, in the root of each and in its modals, in every
/// branch, selected or not, and in both columns of a split, with a modal's own entry counted too. So the id of a
/// route entry names one occurrence of a route, wherever it is. All ids are compared ordinally and
/// case-sensitively.
/// </para>
/// <para>
/// A state is immutable: its windows are copied when it is made, and <see cref="Windows"/> cannot be changed or cast
/// to a collection that can. So a state is safe to share across threads, as far as the routes and metadata values
/// of its entries are, as <see cref="RouteEntry"/> describes. A change to a route that allows one can make two
/// entries equal that were not, but cannot change an id, so the rules above keep holding.
/// </para>
/// <para>
/// Two states are equal when they have equal windows in the same order and the same active window; <c>==</c> and
/// <c>!=</c> agree with <see cref="Equals(NavigationState)"/>. A state's <see cref="object.ToString"/> prints
/// nothing of what it holds, and the exceptions its constructors throw contain no id; a window is named by its
/// position instead.
/// </para>
/// </remarks>
public sealed class NavigationState : IEquatable<NavigationState>
{
    private const string EntryIdRule =
        "The id of a route entry must be used once in the whole state, compared ordinally and case-sensitively, so " +
        "that it names one occurrence of a route: across windows, in the root and the modals of each, in every " +
        "branch, selected or not, and in both columns of a split, a modal's own entry included.";

    private readonly WindowNode[] _windows;
    private readonly Dictionary<string, int> _windowPositions;

    /// <summary>
    /// Initializes a state with the given windows, of which the first is the active one.
    /// </summary>
    /// <param name="windows">
    /// The windows. None <see langword="null"/>, no two with the same id, and no route-entry id used twice among them
    /// all; there may be none, which gives a state equal to <see cref="Empty"/>. The constructor enumerates the
    /// source once and copies all its windows before checking them.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="windows"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="windows"/> has a window that is <see langword="null"/>, two windows with the same id, or a
    /// route-entry id that is used twice. The message gives the positions of the windows, counted from zero, but no
    /// id.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="windows"/> throws while it is enumerated, unchanged, such as the
    /// <see cref="InvalidOperationException"/> of a default <c>ImmutableArray&lt;WindowNode&gt;</c>.
    /// </exception>
    public NavigationState(IEnumerable<WindowNode> windows)
        : this(windows, null, activeRequired: false)
    {
    }

    /// <summary>
    /// Initializes a state with the given windows and active window.
    /// </summary>
    /// <param name="windows">
    /// The windows. At least the active one, none <see langword="null"/>, no two with the same id, and no route-entry
    /// id used twice among them all. The constructor enumerates the source once and copies all its windows before
    /// checking them.
    /// </param>
    /// <param name="activeWindowId">The id of the active window, which must be one of the windows.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="windows"/> or <paramref name="activeWindowId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="windows"/> has a window that is <see langword="null"/>, two windows with the same id, or a
    /// route-entry id that is used twice; or <paramref name="activeWindowId"/> is not the id of one of the windows.
    /// The arguments are checked in order, and the message gives the positions of windows, counted from zero, but
    /// no id.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="windows"/> throws while it is enumerated, unchanged.
    /// </exception>
    public NavigationState(IEnumerable<WindowNode> windows, string activeWindowId)
        : this(windows, activeWindowId, activeRequired: true)
    {
    }

    // Both constructors come here, so that the windows are checked in one way. With activeRequired, the active window
    // id must be given and name a window; without, the first window is the active one, and there is none when there
    // are no windows.
    private NavigationState(IEnumerable<WindowNode> windows, string? activeWindowId, bool activeRequired)
    {
        ArgumentNullException.ThrowIfNull(windows);

        // Enumerated one window at a time into a list of the state's own. A collection expression or ToArray may hand
        // the new array to the source's CopyTo, and a source that kept it could change the state afterwards.
        var list = new List<WindowNode>();
        foreach (WindowNode window in windows)
            list.Add(window);

        WindowNode[] copy = list.ToArray();

        // The position of each window by its id, so that a repeat can name both and the active window is found
        // without a search.
        var positions = new Dictionary<string, int>(copy.Length, StringComparer.Ordinal);
        for (var i = 0; i < copy.Length; i++)
        {
            if (copy[i] is not { } current)
            {
                throw new ArgumentException(
                    $"The window at position {i} of a navigation state is null. Every window of a state must be a " +
                    "window.",
                    nameof(windows));
            }

            if (!positions.TryAdd(current.Id, i))
            {
                throw new ArgumentException(
                    $"The windows at positions {positions[current.Id]} and {i} of a navigation state have the same " +
                    "id. The ids of the windows of a state must be distinct, compared ordinally and " +
                    "case-sensitively, so that an id names one window.",
                    nameof(windows));
            }
        }

        ThrowIfAnEntryIdIsUsedTwice(copy);

        _windowPositions = positions;
        var active = -1;
        if (activeRequired)
            active = RequireActiveWindowPosition(activeWindowId);
        else if (copy.Length > 0)
            active = 0;

        _windows = copy;

        // A read-only wrapper, so that a caller cannot cast Windows back to the array and change the state.
        Windows = new ReadOnlyListView<WindowNode>(copy);
        ActiveWindow = active < 0 ? null : copy[active];
    }

    /// <summary>
    /// Gets the state with no windows, and so no active window.
    /// </summary>
    public static NavigationState Empty { get; } = new([]);

    /// <summary>
    /// Gets the windows, in the order given. It is empty for a state with no windows.
    /// </summary>
    public IReadOnlyList<WindowNode> Windows { get; }

    /// <summary>
    /// Gets the active window, which is one of <see cref="Windows"/>, or <see langword="null"/> when the state has no
    /// windows.
    /// </summary>
    public WindowNode? ActiveWindow { get; }

    /// <summary>
    /// Gets the id of the active window, or <see langword="null"/> when the state has no windows.
    /// </summary>
    public string? ActiveWindowId => ActiveWindow?.Id;

    /// <summary>
    /// Returns the window with an id, or <see langword="null"/> when the state has none with it.
    /// </summary>
    /// <param name="id">The id to look for, compared ordinally and case-sensitively.</param>
    /// <returns>The window, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public WindowNode? FindWindow(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _windowPositions.TryGetValue(id, out int position) ? _windows[position] : null;
    }

    /// <summary>
    /// Returns a state like this one with another window active.
    /// </summary>
    /// <param name="activeWindowId">The id of the window to make active, which must be one of the windows.</param>
    /// <returns>
    /// A state sharing these windows, or this instance if the requested window is already active.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="activeWindowId"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="activeWindowId"/> is not the id of one of the windows.
    /// </exception>
    public NavigationState WithActiveWindow(string activeWindowId)
    {
        WindowNode activeWindow = _windows[RequireActiveWindowPosition(activeWindowId)];
        return ReferenceEquals(activeWindow, ActiveWindow) ? this : new NavigationState(this, activeWindow);
    }

    // Both states own the same validated window set. Changing the selection needs no further tree walk.
    private NavigationState(NavigationState source, WindowNode activeWindow)
    {
        _windows = source._windows;
        _windowPositions = source._windowPositions;
        Windows = source.Windows;
        ActiveWindow = activeWindow;
    }

    private int RequireActiveWindowPosition(string? activeWindowId)
    {
        ArgumentNullException.ThrowIfNull(activeWindowId);
        if (_windowPositions.TryGetValue(activeWindowId, out int position))
            return position;

        throw new ArgumentException(
            "The active window id is not the id of a window of the state. Ids are compared ordinally and " +
            "case-sensitively, and nothing is trimmed. A state with no windows has no active window: use " +
            "NavigationState.Empty.",
            nameof(activeWindowId));
    }

    /// <summary>
    /// Returns a state like this one with the window of the same id replaced by the given window, in the same
    /// place.
    /// </summary>
    /// <param name="window">The window that replaces the one with its id.</param>
    /// <returns>
    /// The new state, with the other windows and the active window id of this one. This state is unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// No window of this state has the id of <paramref name="window"/>, so there is none to replace; or the new
    /// window uses a route-entry id that another window of the state uses, or uses one twice itself. The message
    /// says which, and gives the position of the other window, counted from zero, but no id.
    /// </exception>
    public NavigationState WithWindow(WindowNode window)
    {
        ArgumentNullException.ThrowIfNull(window);
        for (var i = 0; i < _windows.Length; i++)
        {
            if (!string.Equals(_windows[i].Id, window.Id, StringComparison.Ordinal))
                continue;

            WindowNode[] replaced = [.. _windows];
            replaced[i] = window;
            return Rebuild(replaced, i, ActiveWindowId!, nameof(window));
        }

        throw new ArgumentException(
            "No window of the state has the id of the window given, so there is none to replace. Ids are compared " +
            "ordinally and case-sensitively. To add a window, use AddWindow.",
            nameof(window));
    }

    /// <summary>
    /// Returns a state with the windows of this one and the given window after them.
    /// </summary>
    /// <param name="window">The window to add.</param>
    /// <returns>
    /// The new state, with the active window of this one, or with the new window active when this state has no
    /// windows. This state is unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="window"/> has the id of a window of this state; or it uses a route-entry id that a window of
    /// the state uses, or uses one twice itself. The message says which, and gives the position of the other window,
    /// counted from zero, but no id.
    /// </exception>
    public NavigationState AddWindow(WindowNode window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (FindWindow(window.Id) is not null)
        {
            throw new ArgumentException(
                "The window has the id of a window that the state already has. The ids of the windows of a state " +
                "must be distinct, compared ordinally and case-sensitively. To replace a window, use WithWindow.",
                nameof(window));
        }

        return Rebuild([.. _windows, window], _windows.Length, ActiveWindowId ?? window.Id, nameof(window));
    }

    /// <summary>
    /// Determines whether this state equals another: whether they have equal windows in the same order and the same
    /// active window.
    /// </summary>
    /// <param name="other">The state to compare with.</param>
    /// <returns><see langword="true"/> when the states are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(NavigationState? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return string.Equals(ActiveWindowId, other.ActiveWindowId, StringComparison.Ordinal)
            && _windows.AsSpan().SequenceEqual(other._windows);
    }

    /// <summary>
    /// Determines whether this state equals an object: whether it is a state with equal windows in the same order
    /// and the same active window.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal state; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as NavigationState);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(NavigationState)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ActiveWindowId, StringComparer.Ordinal);
        foreach (WindowNode window in _windows)
            hash.Add(window);

        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two states are equal, as <see cref="Equals(NavigationState)"/> does; two that are both
    /// <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(NavigationState? left, NavigationState? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two states are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(NavigationState? left, NavigationState? right)
    {
        return !(left == right);
    }

    // Makes the state for a copy method, whose one parameter is the window it was given, at a position among the new
    // windows. The state this is called on is valid, so the only rule the new windows can break is that a route-entry
    // id is used once, and only through the new window. That is looked for here, before the constructor would report
    // it under a parameter the method does not have, and reported with what the constructor would say: whether the
    // window repeats an id itself or shares one with another window, and the position of that window.
    private static NavigationState Rebuild(WindowNode[] windows, int position, string activeWindowId, string paramName)
    {
        if (FindEntryIdUsedTwice(windows, out int earlier, out int later))
        {
            throw new ArgumentException(
                (earlier == later
                    ? "The window uses the id of a route entry twice. "
                    : $"The window uses the id of a route entry that the window at position " +
                      $"{(earlier == position ? later : earlier)} of the state also uses. ") +
                EntryIdRule,
                paramName);
        }

        return new NavigationState(windows, activeWindowId);
    }

    // The messages give the positions of windows, not ids: the id of a route entry is often built from route values,
    // which can come from a link.
    private static void ThrowIfAnEntryIdIsUsedTwice(WindowNode[] windows)
    {
        if (!FindEntryIdUsedTwice(windows, out int earlier, out int later))
            return;

        throw new ArgumentException(
            (earlier == later
                ? $"The window at position {later} of a navigation state uses the id of a route entry twice. "
                : $"The windows at positions {earlier} and {later} of a navigation state both use the id of a " +
                  "route entry. ") +
            EntryIdRule,
            nameof(windows));
    }

    // Says whether the id of a route entry is used twice among the windows and, when one is, gives the positions of
    // the window that used it first and of the one that used it again, which are the same for a window that repeats
    // an id itself. Each id is looked up as the walk reaches it, so the walk stops at the first repeat.
    private static bool FindEntryIdUsedTwice(WindowNode[] windows, out int earlier, out int later)
    {
        // The position of the window that first used each id.
        var owners = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < windows.Length; i++)
        {
            if (!windows[i].TryAddEntryIds(owners, i, out earlier))
            {
                later = i;
                return true;
            }
        }

        earlier = -1;
        later = -1;
        return false;
    }
}
