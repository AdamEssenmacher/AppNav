using System.Collections;
using System.Collections.Immutable;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class NavigationStateTests
{
    // An id that a message must never repeat.
    private const string SecretId = "s3cret-id";

    [Fact]
    public void TheEmptyStateHasNoWindowsAndNoActiveWindow()
    {
        NavigationState state = NavigationState.Empty;

        Assert.Empty(state.Windows);
        Assert.Null(state.ActiveWindow);
        Assert.Null(state.ActiveWindowId);
        Assert.Same(NavigationState.Empty, NavigationState.Empty);
    }

    [Fact]
    public void AStateMadeWithNoWindowsEqualsTheEmptyState()
    {
        NavigationState state = new([]);

        Assert.Equal(NavigationState.Empty, state);
        Assert.Equal(NavigationState.Empty.GetHashCode(), state.GetHashCode());
        Assert.Null(state.ActiveWindow);
    }

    [Fact]
    public void AStateKeepsItsWindowsInOrderAndTheFirstIsActive()
    {
        WindowNode main = Window("main", "a");
        WindowNode second = Window("second", "b");

        NavigationState state = new([main, second]);

        Assert.Equal(2, state.Windows.Count);
        Assert.Same(main, state.Windows[0]);
        Assert.Same(second, state.Windows[1]);
        Assert.Same(main, state.ActiveWindow);
        Assert.Equal("main", state.ActiveWindowId);
    }

    [Theory]
    [InlineData("main", 0)]
    [InlineData("second", 1)]
    [InlineData("third", 2)]
    public void AStateKeepsTheActiveWindowGiven(string activeWindowId, int position)
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b"), Window("third", "c")], activeWindowId);

        Assert.Equal(activeWindowId, state.ActiveWindowId);
        Assert.Same(state.Windows[position], state.ActiveWindow);
    }

    // There is one way to write a state whose first window is active, so the two constructors give equal states.
    [Fact]
    public void NamingTheFirstWindowAsActiveGivesTheSameStateAsNamingNone()
    {
        NavigationState named = new([Window("main", "a"), Window("second", "b")], "main");
        NavigationState implied = new([Window("main", "a"), Window("second", "b")]);

        Assert.Equal(implied, named);
        Assert.Equal(implied.GetHashCode(), named.GetHashCode());
        Assert.Equal("main", implied.ActiveWindowId);
    }

    [Fact]
    public void NullWindowsThrow()
    {
        Assert.Equal("windows", Assert.Throws<ArgumentNullException>(() => new NavigationState(null!)).ParamName);
        Assert.Equal(
            "windows",
            Assert.Throws<ArgumentNullException>(() => new NavigationState(null!, "main")).ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ANullWindowThrowsAndIsNamedByItsPosition(int position)
    {
        WindowNode?[] windows = [Window("a", "x"), Window("b", "y"), Window(SecretId, "z")];
        windows[position] = null;

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new NavigationState(windows!));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("windows", exception.ParamName);
        Assert.Contains($"position {position} ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // The two windows need not be equal, only to have the same id. Positions count from zero.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 3)]
    [InlineData(2, 3)]
    public void TwoWindowsWithTheSameIdThrowAndAreNamedByTheirPositions(int earlier, int later)
    {
        WindowNode[] windows = [Window("a", "w"), Window("b", "x"), Window("c", "y"), Window("d", "z")];
        windows[earlier] = Window(SecretId, "first");
        windows[later] = Window(SecretId, "second");

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new NavigationState(windows));

        Assert.Equal("windows", exception.ParamName);
        Assert.Contains($"positions {earlier} and {later} ", exception.Message, StringComparison.Ordinal);
        Assert.Contains("same id", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    // Ids are compared ordinally and case-sensitively, and nothing is trimmed, so these are all different ids.
    [Fact]
    public void WindowIdsThatDifferInCaseOrWhiteSpaceAreDistinct()
    {
        NavigationState state = new([Window("a", "w"), Window("A", "x"), Window(" a", "y"), Window("a ", "z")], "A");

        Assert.Equal(4, state.Windows.Count);
        Assert.Same(state.Windows[1], state.ActiveWindow);
    }

    [Fact]
    public void ANullActiveWindowIdThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new NavigationState([Window("main", "a")], null!));

        Assert.Equal("activeWindowId", exception.ParamName);
    }

    [Theory]
    [InlineData("second")]
    [InlineData("Main")]
    [InlineData("main ")]
    [InlineData("")]
    public void AnActiveWindowIdThatNamesNoWindowThrows(string activeWindowId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationState([Window("main", "a"), Window(SecretId, "b")], activeWindowId));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("activeWindowId", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // A state with no windows has no active window, so no id can be given for one.
    [Fact]
    public void AnActiveWindowIdWithNoWindowsThrows()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new NavigationState([], "main"));

        Assert.Equal("activeWindowId", exception.ParamName);
        Assert.Contains("NavigationState.Empty", exception.Message, StringComparison.Ordinal);
    }

    // The windows are checked before the active window id.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        Assert.Equal(
            "windows",
            Assert.Throws<ArgumentNullException>(() => new NavigationState(null!, null!)).ParamName);
        Assert.Equal(
            "windows",
            Assert.Throws<ArgumentException>(
                () => new NavigationState([Window("a", "x"), Window("a", "y")], "none")).ParamName);
        Assert.Equal(
            "windows",
            Assert.Throws<ArgumentException>(
                () => new NavigationState([Window("a", "x"), Window("b", "x")], null!)).ParamName);
        Assert.Equal(
            "activeWindowId",
            Assert.Throws<ArgumentNullException>(() => new NavigationState([Window("a", "x")], null!)).ParamName);
    }

    // The places an entry can be in a window. Each puts an entry with the given id in one of them, under ids of its
    // own for everything else, so that two of them in one state share nothing but that entry id.
    public static TheoryData<string> Places =>
    [
        "root stack",
        "root stack under the top",
        "selected branch",
        "unselected branch",
        "host inside a branch",
        "primary column",
        "secondary column",
        "branch inside a column",
        "modal entry",
        "modal content",
        "modal under the top modal",
    ];

    public static TheoryData<string, string> PairsOfPlaces
    {
        get
        {
            var pairs = new TheoryData<string, string>();
            foreach (string first in Places.Select(row => row.Data))
            {
                foreach (string second in Places.Select(row => row.Data))
                    pairs.Add(first, second);
            }

            return pairs;
        }
    }

    // The id of a route entry is used once in the whole state: whatever two places it is in, in two windows, the state
    // is refused, and the message names the two windows by position and never the id.
    [Theory]
    [MemberData(nameof(PairsOfPlaces))]
    public void AnEntryIdUsedInTwoWindowsThrows(string first, string second)
    {
        WindowNode[] windows =
        [
            Window("plain", "unrelated"),
            WindowWithEntryAt("one", first, SecretId),
            WindowWithEntryAt("two", second, SecretId),
        ];

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new NavigationState(windows));

        Assert.Equal("windows", exception.ParamName);
        Assert.Contains("positions 1 and 2 ", exception.Message, StringComparison.Ordinal);
        Assert.Contains("route entry", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    // Each window alone is fine, and so are the two together when the entries have different ids.
    [Theory]
    [MemberData(nameof(PairsOfPlaces))]
    public void EntriesWithDifferentIdsInTwoWindowsAreAccepted(string first, string second)
    {
        NavigationState state = new(
        [
            WindowWithEntryAt("one", first, "entry-one"),
            WindowWithEntryAt("two", second, "entry-two"),
        ]);

        Assert.Equal(2, state.Windows.Count);
    }

    // Within one window, a stack keeps its own entries apart, but nothing else does until the window is in a state:
    // the same id in two branches, in two columns, in the root and a modal, or in two modals.
    [Theory]
    [InlineData("two branches")]
    [InlineData("two columns")]
    [InlineData("root and modal entry")]
    [InlineData("root and modal content")]
    [InlineData("modal entry and its content")]
    [InlineData("two modals")]
    public void AnEntryIdUsedTwiceInOneWindowThrows(string where)
    {
        StackNode a = Stack("stack-a", SecretId);
        StackNode b = Stack("stack-b", "other", SecretId);
        WindowNode window = where switch
        {
            "two branches" => new WindowNode("w", new BranchHostNode(
                "tabs",
                [new NavigationBranch("a", a), new NavigationBranch("b", b)],
                "a")),
            "two columns" => new WindowNode("w", new SplitNode("split", a, b)),
            "root and modal entry" => new WindowNode("w", a, [new ModalNode("m", Entry(SecretId))]),
            "root and modal content" => new WindowNode("w", a, [new ModalNode("m", Entry("owner"), b)]),
            "modal entry and its content" => new WindowNode("w", null, [new ModalNode("m", Entry(SecretId), b)]),
            _ => new WindowNode("w", null, [new ModalNode("m", Entry(SecretId)), new ModalNode("n", Entry(SecretId))]),
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationState([Window("plain", "unrelated"), window]));

        Assert.Equal("windows", exception.ParamName);
        Assert.Contains("position 1 ", exception.Message, StringComparison.Ordinal);
        Assert.Contains("twice", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    // Entry ids are compared ordinally and case-sensitively, and nothing is trimmed, so these are different ids.
    [Fact]
    public void EntryIdsThatDifferInCaseOrWhiteSpaceAreDistinct()
    {
        NavigationState state = new([Window("one", "a"), Window("two", "A"), Window("three", " a")]);

        Assert.Equal(3, state.Windows.Count);
    }

    // The same route can be anywhere in a state more than once, under different entry ids, and node ids need not be
    // distinct across the state.
    [Fact]
    public void TheSameRouteAndTheSameNodeIdsCanBeInAStateMoreThanOnce()
    {
        NavigationState state = new(
        [
            new WindowNode("one", Stack("root", "a"), [new ModalNode("modal", Entry("b"))]),
            new WindowNode("two", Stack("root", "c"), [new ModalNode("modal", Entry("d"))]),
        ]);

        Assert.Equal(2, state.Windows.Count);
    }

    [Fact]
    public void TheWindowsAreCopiedSoALaterChangeToTheirSourceDoesNotChangeTheState()
    {
        WindowNode main = Window("main", "a");
        List<WindowNode> source = [main, Window("second", "b")];

        NavigationState state = new(source);
        source.Clear();
        source.Add(Window("other", "c"));

        Assert.Equal(2, state.Windows.Count);
        Assert.Same(main, state.ActiveWindow);
    }

    // A collection that keeps whatever array it is asked to copy itself into, as a hostile or careless one could. The
    // state never hands it one, so it has nothing of the state's to change.
    [Fact]
    public void ACollectionThatKeepsTheArrayItCopiesToCannotChangeTheState()
    {
        WindowNode main = Window("main", "a");
        WindowNode second = Window("second", "b");
        var source = new KeepingCollection([main, second]);

        NavigationState state = new(source, "second");
        foreach (WindowNode?[] kept in source.Kept)
            Array.Clear(kept);

        Assert.Same(main, state.Windows[0]);
        Assert.Same(second, state.Windows[1]);
        Assert.Same(second, state.ActiveWindow);
    }

    // A default ImmutableArray is not null and not empty: enumerating it throws, and that exception is not replaced.
    [Fact]
    public void ADefaultImmutableArrayThrowsItsOwnException()
    {
        ImmutableArray<WindowNode> windows = default;

        Assert.Throws<InvalidOperationException>(() => new NavigationState(windows));
        Assert.Equal(NavigationState.Empty, new NavigationState(ImmutableArray<WindowNode>.Empty));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASourceExceptionIsReportedBeforeDuplicateEntryIds(bool specifyActiveWindow)
    {
        var thrown = new InvalidOperationException("from the window source");
        IEnumerable<WindowNode> Windows()
        {
            yield return Window("main", "shared");
            yield return Window("second", "shared");
            throw thrown;
        }

        Assert.Same(thrown, Assert.Throws<InvalidOperationException>(() => specifyActiveWindow
            ? new NavigationState(Windows(), "main")
            : new NavigationState(Windows())));
    }

    [Fact]
    public void TheWindowsAreEnumeratedOnce()
    {
        var enumerations = 0;
        IEnumerable<WindowNode> Windows()
        {
            enumerations++;
            yield return Window("main", "a");
            yield return Window("second", "b");
        }

        NavigationState state = new(Windows(), "second");

        Assert.Equal(1, enumerations);
        Assert.Equal(2, state.Windows.Count);
    }

    [Fact]
    public void TheWindowsCannotBeChangedThroughTheList()
    {
        WindowNode[] source = [Window("main", "a"), Window("second", "b")];
        NavigationState state = new(source);

        Assert.False(state.Windows is ICollection<WindowNode>);
        Assert.False(state.Windows is System.Collections.ICollection);
        Assert.Same(state.Windows, state.Windows);
    }

    [Fact]
    public void FindWindowGivesTheWindowWithAnIdOrNull()
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b")]);

        Assert.Same(state.Windows[0], state.FindWindow("main"));
        Assert.Same(state.Windows[1], state.FindWindow("second"));
        Assert.Null(state.FindWindow("Main"));
        Assert.Null(state.FindWindow("main "));
        Assert.Null(state.FindWindow(""));
        Assert.Null(NavigationState.Empty.FindWindow("main"));
        Assert.Equal("id", Assert.Throws<ArgumentNullException>(() => state.FindWindow(null!)).ParamName);
    }

    [Fact]
    public void AStateWithAnotherWindowActiveKeepsItsWindows()
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b")]);

        NavigationState copy = state.WithActiveWindow("second");

        Assert.Equal("second", copy.ActiveWindowId);
        Assert.Same(state.Windows[1], copy.ActiveWindow);
        Assert.Same(state.Windows, copy.Windows);
        Assert.Same(copy, copy.WithActiveWindow("second"));
        Assert.Equal("main", state.ActiveWindowId);
        Assert.Equal(state, copy.WithActiveWindow("main"));
    }

    [Fact]
    public void SwitchingWindowsAllocatesIndependentlyOfTheNumberOfEntries()
    {
        NavigationState small = StateWithEntriesPerWindow(1);
        NavigationState large = StateWithEntriesPerWindow(100);

        _ = MeasureSwitches(small);
        _ = MeasureSwitches(large);
        long smallBytes = MeasureSwitches(small);
        long largeBytes = MeasureSwitches(large);

        Assert.InRange(largeBytes, 0, smallBytes + 1024);

        static NavigationState StateWithEntriesPerWindow(int count) => new(
            Enumerable.Range(0, 10).Select(w => new WindowNode(
                $"window-{w}",
                new StackNode("root", Enumerable.Range(0, count).Select(e => Entry($"{w}-{e}"))))));

        static long MeasureSwitches(NavigationState state)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
            {
                state = state.WithActiveWindow("window-1");
                state = state.WithActiveWindow("window-0");
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            GC.KeepAlive(state);
            return allocated;
        }
    }

    [Fact]
    public void MakingAWindowActiveThatTheStateDoesNotHaveThrows()
    {
        NavigationState state = new([Window("main", "a"), Window(SecretId, "b")]);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => state.WithActiveWindow("Main"));

        Assert.Equal("activeWindowId", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        Assert.Equal(
            "activeWindowId",
            Assert.Throws<ArgumentNullException>(() => state.WithActiveWindow(null!)).ParamName);
        Assert.Equal(
            "activeWindowId",
            Assert.Throws<ArgumentException>(() => NavigationState.Empty.WithActiveWindow("main")).ParamName);
    }

    [Theory]
    [InlineData("main", 0)]
    [InlineData("second", 1)]
    [InlineData("third", 2)]
    public void AStateWithAWindowReplacedKeepsItsPlaceAndTheActiveWindowId(string id, int position)
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b"), Window("third", "c")], "second");
        WindowNode replacement = new(id, Stack("root", "replaced-1", "replaced-2"));

        NavigationState copy = state.WithWindow(replacement);

        Assert.Equal(3, copy.Windows.Count);
        for (var i = 0; i < 3; i++)
            Assert.Same(i == position ? replacement : state.Windows[i], copy.Windows[i]);

        Assert.Equal("second", copy.ActiveWindowId);
        Assert.Same(copy.Windows[1], copy.ActiveWindow);
        Assert.NotSame(replacement, state.Windows[position]);
    }

    // The window replaced no longer counts, so its entry ids can be used again by its replacement.
    [Fact]
    public void AReplacementCanKeepTheEntryIdsOfTheWindowItReplaces()
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b")]);
        WindowNode pushed = new("main", ((StackNode)state.Windows[0].Root!).Push(Entry("pushed")));

        NavigationState copy = state.WithWindow(pushed);

        Assert.Equal(2, ((StackNode)copy.ActiveWindow!.Root!).Entries.Count);
    }

    [Fact]
    public void ReplacingAWindowThatTheStateDoesNotHaveThrows()
    {
        NavigationState state = new([Window("main", "a")]);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => state.WithWindow(Window(SecretId, "b")));

        Assert.Equal("window", exception.ParamName);
        Assert.Contains("AddWindow", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        Assert.Equal("window", Assert.Throws<ArgumentNullException>(() => state.WithWindow(null!)).ParamName);
        Assert.Equal(
            "window",
            Assert.Throws<ArgumentException>(() => NavigationState.Empty.WithWindow(Window("main", "a"))).ParamName);
    }

    // A replacement is checked against the rest of the state. The failure names the method's own parameter, and says
    // which window of the state the id is shared with, by its position, whichever side of the replacement it is on.
    [Theory]
    [InlineData("first", 2)]
    [InlineData("third", 0)]
    public void AReplacementThatSharesAnEntryIdWithAnotherWindowNamesThatWindow(string sharedWith, int position)
    {
        NavigationState state = new(
        [
            Window("first", sharedWith == "first" ? SecretId : "a"),
            Window("second", "b"),
            Window("third", sharedWith == "third" ? SecretId : "c"),
        ]);
        string replaced = sharedWith == "first" ? "third" : "first";

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => state.WithWindow(Window(replaced, SecretId)));

        Assert.Equal("window", exception.ParamName);
        Assert.Contains(
            $"the window at position {2 - position} of the state also uses",
            exception.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain("twice", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AReplacementThatUsesAnEntryIdTwiceItselfSaysSo()
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b")]);
        WindowNode replacement = new("second", Stack("root", SecretId), [new ModalNode("m", Entry(SecretId))]);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => state.WithWindow(replacement));

        Assert.Equal("window", exception.ParamName);
        Assert.Contains("The window uses the id of a route entry twice", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("position", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AddWindowPutsAWindowAfterTheOthersAndKeepsTheActiveWindow()
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b")], "second");
        WindowNode added = Window("third", "c");

        NavigationState copy = state.AddWindow(added);

        Assert.Equal(3, copy.Windows.Count);
        Assert.Same(state.Windows[0], copy.Windows[0]);
        Assert.Same(state.Windows[1], copy.Windows[1]);
        Assert.Same(added, copy.Windows[2]);
        Assert.Equal("second", copy.ActiveWindowId);
        Assert.Equal(2, state.Windows.Count);
    }

    [Fact]
    public void AWindowAddedToAStateWithNoWindowsIsActive()
    {
        WindowNode added = Window("main", "a");

        NavigationState copy = NavigationState.Empty.AddWindow(added);

        Assert.Same(added, Assert.Single(copy.Windows));
        Assert.Same(added, copy.ActiveWindow);
        Assert.Equal(new NavigationState([Window("main", "a")]), copy);
        Assert.Empty(NavigationState.Empty.Windows);
    }

    [Fact]
    public void AddingAWindowWithAnIdTheStateAlreadyHasThrows()
    {
        NavigationState state = new([Window(SecretId, "a")]);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => state.AddWindow(Window(SecretId, "b")));

        Assert.Equal("window", exception.ParamName);
        Assert.Contains("WithWindow", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        Assert.Equal("window", Assert.Throws<ArgumentNullException>(() => state.AddWindow(null!)).ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AddingAWindowThatSharesAnEntryIdWithAnotherWindowNamesThatWindow(int position)
    {
        string[] entryIds = ["a", "b"];
        entryIds[position] = SecretId;
        NavigationState state = new([Window("main", entryIds[0]), Window("second", entryIds[1])]);

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => state.AddWindow(Window("third", SecretId)));

        Assert.Equal("window", exception.ParamName);
        Assert.Contains(
            $"the window at position {position} of the state also uses",
            exception.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AddingAWindowThatUsesAnEntryIdTwiceItselfSaysSo()
    {
        NavigationState state = new([Window("main", "a")]);
        WindowNode added = new("second", Stack("root", SecretId), [new ModalNode("m", Entry(SecretId))]);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => state.AddWindow(added));

        Assert.Equal("window", exception.ParamName);
        Assert.Contains("The window uses the id of a route entry twice", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    // A tree whose branches share one node holds every entry of that node many times over: two branches of the same
    // host at each of 40 levels reach the one stack by more paths than could ever be walked. Each id is checked as
    // the walk reaches it, so the walk stops at the second path, and the state is refused at once.
    [Fact]
    public void ATreeThatSharesANodeBetweenBranchesIsRefusedWithoutWalkingEveryPath()
    {
        NavigationNode node = Stack("leaf", "a");
        for (var depth = 0; depth < 40; depth++)
        {
            node = new BranchHostNode(
                "host-" + depth.ToString(System.Globalization.CultureInfo.InvariantCulture),
                [new NavigationBranch("left", node), new NavigationBranch("right", node)],
                "left");
        }

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationState([new WindowNode("main", node)]));

        Assert.Equal("windows", exception.ParamName);
        Assert.Contains("twice", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StatesWithEqualWindowsAndTheSameActiveWindowAreEqual()
    {
        NavigationState left = new([Window("main", "a"), Window("second", "b")], "second");
        NavigationState right = new([Window("main", "a"), Window("second", "b")], "second");

        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    public static TheoryData<string, NavigationState> DifferentStates => new()
    {
        { "another active window", new NavigationState([Window("main", "a"), Window("second", "b")], "main") },
        { "the windows in another order", new NavigationState([Window("second", "b"), Window("main", "a")], "second") },
        { "one window fewer", new NavigationState([Window("second", "b")], "second") },
        {
            "one window more",
            new NavigationState([Window("main", "a"), Window("second", "b"), Window("third", "c")], "second")
        },
        { "a window with another id", new NavigationState([Window("other", "a"), Window("second", "b")], "second") },
        { "a window with other content", new NavigationState([Window("main", "x"), Window("second", "b")], "second") },
        { "no windows", NavigationState.Empty },
    };

    [Theory]
    [MemberData(nameof(DifferentStates))]
    public void StatesThatDifferAreNotEqual(string difference, NavigationState other)
    {
        NavigationState state = new([Window("main", "a"), Window("second", "b")], "second");

        Assert.False(state.Equals(other), difference);
        Assert.False(other.Equals(state), difference);
        Assert.False(state == other, difference);
        Assert.True(state != other, difference);
    }

    // Unequal states may share a hash code, so this counts the distinct codes of ten states that differ in one thing
    // rather than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnEveryWindowAndTheActiveWindow()
    {
        var byFirst = new HashSet<int>();
        var byMiddle = new HashSet<int>();
        var byLast = new HashSet<int>();
        var byActive = new HashSet<int>();
        WindowNode[] ten = [.. Enumerable.Range(0, 10).Select(i => Window("w" + i, "e" + i))];
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byFirst.Add(Three("x-" + text, "y", "z").GetHashCode());
            byMiddle.Add(Three("x", "y-" + text, "z").GetHashCode());
            byLast.Add(Three("x", "y", "z-" + text).GetHashCode());
            byActive.Add(new NavigationState(ten, "w" + text).GetHashCode());
        }

        Assert.True(byFirst.Count > 1);
        Assert.True(byMiddle.Count > 1);
        Assert.True(byLast.Count > 1);
        Assert.True(byActive.Count > 1);
    }

    // A state of three windows, a, b and c, each with one entry of the given id.
    private static NavigationState Three(string first, string second, string third)
    {
        return new NavigationState([Window("a", first), Window("b", second), Window("c", third)]);
    }

    [Fact]
    public void AStateEqualsItselfAndNotNullOrAnotherType()
    {
        NavigationState state = new([Window("main", "a")]);
        NavigationState same = state;
        NavigationState? none = null;

        Assert.True(state.Equals(same));
        Assert.True(state == same);
        Assert.False(state.Equals((NavigationState?)null));
        Assert.False(state.Equals((object?)null));
        Assert.False(state.Equals("main"));
        Assert.False(state.Equals(state.ActiveWindow));
        Assert.True(none == null);
        Assert.False(state == none);
        Assert.False(none == state);
        Assert.True(state != none);
    }

    [Fact]
    public void ToStringShowsNothingOfWhatTheStateHolds()
    {
        NavigationState state = new([Window(SecretId, SecretId)], SecretId);

        Assert.Equal("AdamE.AppNav.State.NavigationState", state.ToString());
    }

    // A whole navigation written with the copy methods: push an entry onto the root stack of the active window.
    [Fact]
    public void TheCopiesComposeFromAnEntryToTheState()
    {
        NavigationState state = new([Window("main", "home"), Window("second", "other")]);
        WindowNode window = state.ActiveWindow!;
        var stack = (StackNode)window.Root!;

        NavigationState copy = state.WithWindow(window.WithRoot(stack.Push(Entry("item"))));

        Assert.Equal(
            new NavigationState([new WindowNode("main", Stack("root", "home", "item")), Window("second", "other")]),
            copy);
        Assert.Single(((StackNode)state.ActiveWindow!.Root!).Entries);
    }

    // Hands out its items like any collection, and keeps every array that CopyTo is given.
    private sealed class KeepingCollection(WindowNode[] items) : ICollection<WindowNode>
    {
        public List<WindowNode?[]> Kept { get; } = [];

        public int Count => items.Length;

        public bool IsReadOnly => true;

        public void CopyTo(WindowNode[] array, int arrayIndex)
        {
            Kept.Add(array);
            items.CopyTo(array, arrayIndex);
        }

        public IEnumerator<WindowNode> GetEnumerator()
        {
            return ((IEnumerable<WindowNode>)items).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public bool Contains(WindowNode item)
        {
            return Array.IndexOf(items, item) >= 0;
        }

        public void Add(WindowNode item)
        {
            throw new NotSupportedException();
        }

        public void Clear()
        {
            throw new NotSupportedException();
        }

        public bool Remove(WindowNode item)
        {
            throw new NotSupportedException();
        }
    }

    // A window with an entry of the given id in one place, and ids built from the window's own id everywhere else.
    private static WindowNode WindowWithEntryAt(string windowId, string place, string entryId)
    {
        RouteEntry entry = Entry(entryId);
        RouteEntry Other(string name) => Entry($"{windowId}-{name}");
        StackNode Plain(string name) => new($"{windowId}-{name}", [Other(name)]);
        StackNode With(string name) => new($"{windowId}-{name}", [entry]);
        BranchHostNode Host(string name, NavigationNode first, NavigationNode second) => new(
            $"{windowId}-{name}",
            [new NavigationBranch("first", first), new NavigationBranch("second", second)],
            "first");

        return place switch
        {
            "root stack" => new WindowNode(windowId, With("root")),
            "root stack under the top" => new WindowNode(
                windowId,
                new StackNode($"{windowId}-root", [entry, Other("top")])),
            "selected branch" => new WindowNode(windowId, Host("tabs", With("a"), Plain("b"))),
            "unselected branch" => new WindowNode(windowId, Host("tabs", Plain("a"), With("b"))),
            "host inside a branch" => new WindowNode(
                windowId,
                Host("outer", Plain("a"), Host("inner", Plain("b"), With("c")))),
            "primary column" => new WindowNode(windowId, new SplitNode($"{windowId}-split", With("p"), Plain("s"))),
            "secondary column" => new WindowNode(windowId, new SplitNode($"{windowId}-split", Plain("p"), With("s"))),
            "branch inside a column" => new WindowNode(
                windowId,
                new SplitNode($"{windowId}-split", Plain("p"), Host("tabs", Plain("a"), With("b")))),
            "modal entry" => new WindowNode(windowId, Plain("root"), [new ModalNode("m", entry)]),
            "modal content" => new WindowNode(
                windowId,
                Plain("root"),
                [new ModalNode("m", Other("owner"), With("steps"))]),
            "modal under the top modal" => new WindowNode(
                windowId,
                null,
                [new ModalNode("m", entry), new ModalNode("n", Other("top"))]),
            _ => throw new ArgumentOutOfRangeException(nameof(place), place, "Not a place of these tests."),
        };
    }

    private static RouteEntry Entry(string id)
    {
        return new RouteEntry(id, new ProductRoute("42"));
    }

    private static StackNode Stack(string id, params string[] entryIds)
    {
        return new StackNode(id, entryIds.Select(Entry));
    }

    // A window whose root is a stack named "root" with one entry of the given id.
    private static WindowNode Window(string id, string entryId)
    {
        return new WindowNode(id, Stack("root", entryId));
    }
}
