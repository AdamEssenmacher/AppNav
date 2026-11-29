using System.Collections;
using System.Collections.Immutable;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class WindowNodeTests
{
    // An id that a message must never repeat.
    private const string SecretId = "s3cret-id";

    // Texts that are empty or only white space: a space, a tab, and a mix of a space, a tab, a line feed, a carriage
    // return, a no-break space and an em space.
    public static TheoryData<string> BlankIds => new()
    {
        "",
        " ",
        "\t",
        " \t\n\r\u00A0\u2003",
    };

    [Fact]
    public void AWindowWithOnlyAnIdShowsNothing()
    {
        WindowNode window = new("main");

        Assert.Equal("main", window.Id);
        Assert.Null(window.Root);
        Assert.Empty(window.Modals);
        Assert.Null(window.TopModal);
    }

    [Fact]
    public void AWindowKeepsItsRoot()
    {
        StackNode root = Stack("root", "home");

        WindowNode window = new("main", root);

        Assert.Same(root, window.Root);
        Assert.Empty(window.Modals);
        Assert.Null(window.TopModal);
    }

    [Fact]
    public void ANullRootGivesAWindowWithNoRoot()
    {
        WindowNode window = new("main", null);

        Assert.Null(window.Root);
        Assert.Equal(new WindowNode("main"), window);
    }

    [Fact]
    public void TheRootCanBeAStackAHostOrASplit()
    {
        BranchHostNode host = new("tabs", [new NavigationBranch("home", Stack("s", "a"))], "home");
        SplitNode split = new("mail", Stack("list", "a"), Stack("detail", "b"));

        Assert.Same(host, new WindowNode("main", host).Root);
        Assert.Same(split, new WindowNode("main", split).Root);
        Assert.Same(host, new WindowNode("main", host, [Modal("m")]).Root);
    }

    [Fact]
    public void AWindowKeepsItsModalsInOrderAndTheLastIsOnTop()
    {
        StackNode root = Stack("root", "home");
        ModalNode first = Modal("first");
        ModalNode second = Modal("second");
        ModalNode third = Modal("third");

        WindowNode window = new("main", root, [first, second, third]);

        Assert.Same(root, window.Root);
        Assert.Equal(3, window.Modals.Count);
        Assert.Same(first, window.Modals[0]);
        Assert.Same(second, window.Modals[1]);
        Assert.Same(third, window.Modals[2]);
        Assert.Same(third, window.TopModal);
    }

    // A modal can be shown over a window with nothing at its root, as a sign-in sheet over an empty window is.
    [Fact]
    public void AWindowCanHaveModalsAndNoRoot()
    {
        ModalNode modal = Modal("sign-in");

        WindowNode window = new("main", null, [modal]);

        Assert.Null(window.Root);
        Assert.Same(modal, window.TopModal);
    }

    [Theory]
    [InlineData(" main")]
    [InlineData("main ")]
    [InlineData("\tMain\n")]
    public void TheIdIsKeptAsGiven(string id)
    {
        Assert.Equal(id, new WindowNode(id).Id);
    }

    [Fact]
    public void ANullIdThrows()
    {
        Assert.Equal("id", Assert.Throws<ArgumentNullException>(() => new WindowNode(null!)).ParamName);
        Assert.Equal(
            "id",
            Assert.Throws<ArgumentNullException>(() => new WindowNode(null!, Stack("s", "a"))).ParamName);
        Assert.Equal("id", Assert.Throws<ArgumentNullException>(() => new WindowNode(null!, null, [])).ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankIds))]
    public void ABlankIdThrows(string id)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new WindowNode(id));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void NullModalsThrow()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new WindowNode("main", null, null!));

        Assert.Equal("modals", exception.ParamName);
    }

    [Fact]
    public void TheIdIsCheckedBeforeTheModals()
    {
        Assert.Equal("id", Assert.Throws<ArgumentException>(() => new WindowNode(" ", null, null!)).ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ANullModalThrowsAndIsNamedByItsPosition(int position)
    {
        ModalNode?[] modals = [Modal("a"), Modal("b"), Modal(SecretId)];
        modals[position] = null;

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new WindowNode("main", null, modals!));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("modals", exception.ParamName);
        Assert.Contains($"position {position} ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // The two modals need not be equal, only to have the same id. Positions count from zero.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 3)]
    [InlineData(2, 3)]
    public void TwoModalsWithTheSameIdThrowAndAreNamedByTheirPositions(int earlier, int later)
    {
        ModalNode[] modals = [Modal("a"), Modal("b"), Modal("c"), Modal("d")];
        modals[earlier] = new ModalNode(SecretId, Entry("x"));
        modals[later] = new ModalNode(SecretId, Entry("y"));

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new WindowNode(SecretId, null, modals));

        Assert.Equal("modals", exception.ParamName);
        Assert.Contains($"positions {earlier} and {later} ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
    }

    // Ids are compared ordinally and case-sensitively, and nothing is trimmed, so these are all different ids.
    [Fact]
    public void ModalIdsThatDifferInCaseOrWhiteSpaceAreDistinct()
    {
        WindowNode window = new("main", null, [Modal("a"), Modal("A"), Modal(" a"), Modal("a ")]);

        Assert.Equal(4, window.Modals.Count);
    }

    [Fact]
    public void TheModalsAreCopiedSoALaterChangeToTheirSourceDoesNotChangeTheWindow()
    {
        ModalNode first = Modal("first");
        List<ModalNode> source = [first, Modal("second")];

        WindowNode window = new("main", null, source);
        source.Clear();
        source.Add(Modal("other"));

        Assert.Equal(2, window.Modals.Count);
        Assert.Same(first, window.Modals[0]);
        Assert.Equal("second", window.TopModal!.Id);
    }

    // A collection that keeps whatever array it is asked to copy itself into, as a hostile or careless one could. The
    // window never hands it one, so it has nothing of the window's to change.
    [Fact]
    public void ACollectionThatKeepsTheArrayItCopiesToCannotChangeTheWindow()
    {
        ModalNode first = Modal("first");
        ModalNode second = Modal("second");
        var source = new KeepingCollection([first, second]);

        WindowNode window = new("main", null, source);
        foreach (ModalNode?[] kept in source.Kept)
            Array.Clear(kept);

        Assert.Same(first, window.Modals[0]);
        Assert.Same(second, window.Modals[1]);
        Assert.Same(second, window.TopModal);
    }

    // A default ImmutableArray is not null and not empty: enumerating it throws, and that exception is not replaced.
    [Fact]
    public void ADefaultImmutableArrayThrowsItsOwnException()
    {
        ImmutableArray<ModalNode> modals = default;

        Assert.Throws<InvalidOperationException>(() => new WindowNode("main", null, modals));
        Assert.Empty(new WindowNode("main", null, ImmutableArray<ModalNode>.Empty).Modals);
    }

    [Fact]
    public void TheModalsAreEnumeratedOnce()
    {
        var enumerations = 0;
        IEnumerable<ModalNode> Modals()
        {
            enumerations++;
            yield return Modal("a");
            yield return Modal("b");
        }

        WindowNode window = new("main", null, Modals());

        Assert.Equal(1, enumerations);
        Assert.Equal(2, window.Modals.Count);
    }

    [Fact]
    public void TheModalsCannotBeChangedThroughTheList()
    {
        ModalNode[] source = [Modal("a"), Modal("b")];
        WindowNode window = new("main", null, source);

        Assert.IsNotType<ModalNode[]>(window.Modals);
        IList<ModalNode> list = Assert.IsAssignableFrom<IList<ModalNode>>(window.Modals);
        Assert.True(list.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => list[0] = Modal("c"));
        Assert.Throws<NotSupportedException>(() => list.Add(Modal("c")));
        Assert.Same(window.Modals, window.Modals);
    }

    [Fact]
    public void AWindowWithAnotherRootKeepsItsIdAndModals()
    {
        WindowNode window = new("main", Stack("root", "a"), [Modal("m")]);
        StackNode other = Stack("root", "a", "b");

        WindowNode copy = window.WithRoot(other);

        Assert.Equal("main", copy.Id);
        Assert.Same(other, copy.Root);
        Assert.Equal(window.Modals, copy.Modals);
        Assert.Equal(Stack("root", "a"), window.Root);
        Assert.Null(window.WithRoot(null).Root);
        Assert.Single(window.WithRoot(null).Modals);
    }

    [Fact]
    public void AWindowWithOtherModalsKeepsItsIdAndRoot()
    {
        StackNode root = Stack("root", "a");
        WindowNode window = new("main", root, [Modal("m")]);
        ModalNode other = Modal("other");

        WindowNode copy = window.WithModals([other]);

        Assert.Equal("main", copy.Id);
        Assert.Same(root, copy.Root);
        Assert.Same(other, Assert.Single(copy.Modals));
        Assert.Equal("m", window.TopModal!.Id);
        Assert.Empty(window.WithModals([]).Modals);
        Assert.Same(root, window.WithModals([]).Root);
    }

    // The copy is made by the constructor, so its rules hold.
    [Fact]
    public void AWindowWithOtherModalsIsCheckedAsANewWindowIs()
    {
        WindowNode window = new("main");

        Assert.Equal("modals", Assert.Throws<ArgumentNullException>(() => window.WithModals(null!)).ParamName);
        Assert.Equal(
            "modals",
            Assert.Throws<ArgumentException>(() => window.WithModals([Modal("a"), null!])).ParamName);
        Assert.Equal(
            "modals",
            Assert.Throws<ArgumentException>(() => window.WithModals([Modal("a"), Modal("a")])).ParamName);
    }

    [Fact]
    public void PushModalPutsAModalOnTop()
    {
        WindowNode window = new("main", Stack("root", "a"), [Modal("first")]);
        ModalNode pushed = Modal("second");

        WindowNode copy = window.PushModal(pushed);

        Assert.Equal(2, copy.Modals.Count);
        Assert.Same(window.Modals[0], copy.Modals[0]);
        Assert.Same(pushed, copy.TopModal);
        Assert.Same(window.Root, copy.Root);
        Assert.Single(window.Modals);
        Assert.Same(pushed, new WindowNode("main").PushModal(pushed).TopModal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void PushModalRefusesAModalWithAnIdTheWindowAlreadyHas(int position)
    {
        string[] ids = ["a", "b"];
        ids[position] = SecretId;
        WindowNode window = new("main", null, ids.Select(Modal));

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => window.PushModal(new ModalNode(SecretId, Entry("other"))));

        Assert.Equal("modal", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        Assert.Equal("modal", Assert.Throws<ArgumentNullException>(() => window.PushModal(null!)).ParamName);
    }

    [Fact]
    public void PopModalRemovesTheModalOnTop()
    {
        WindowNode window = new("main", Stack("root", "a"), [Modal("first"), Modal("second")]);

        WindowNode copy = window.PopModal();

        Assert.Same(window.Modals[0], Assert.Single(copy.Modals));
        Assert.Same(window.Root, copy.Root);
        Assert.Equal(2, window.Modals.Count);
        Assert.Empty(copy.PopModal().Modals);
        Assert.Equal(window, copy.PushModal(window.TopModal!));
    }

    [Fact]
    public void PopModalRefusesAWindowWithNoModals()
    {
        WindowNode window = new(SecretId, Stack(SecretId, SecretId));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => window.PopModal());

        Assert.Contains("no modals", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowsWithEqualContentAreEqual()
    {
        WindowNode left = new("main", Stack("root", "a"), [Modal("m"), Modal("n")]);
        WindowNode right = new("main", Stack("root", "a"), [Modal("m"), Modal("n")]);

        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.Equal(new WindowNode("main"), new WindowNode("main"));
        Assert.Equal(new WindowNode("main").GetHashCode(), new WindowNode("main").GetHashCode());
    }

    public static TheoryData<string, WindowNode> DifferentWindows => new()
    {
        { "another id", new WindowNode("other", Stack("root", "a"), [Modal("m"), Modal("n")]) },
        { "an id that differs in case", new WindowNode("Main", Stack("root", "a"), [Modal("m"), Modal("n")]) },
        { "another root", new WindowNode("main", Stack("root", "b"), [Modal("m"), Modal("n")]) },
        { "no root", new WindowNode("main", null, [Modal("m"), Modal("n")]) },
        { "the modals in another order", new WindowNode("main", Stack("root", "a"), [Modal("n"), Modal("m")]) },
        { "one modal fewer", new WindowNode("main", Stack("root", "a"), [Modal("m")]) },
        { "one modal more", new WindowNode("main", Stack("root", "a"), [Modal("m"), Modal("n"), Modal("o")]) },
        { "no modals", new WindowNode("main", Stack("root", "a")) },
        { "another modal", new WindowNode("main", Stack("root", "a"), [Modal("m"), Modal("x")]) },
    };

    [Theory]
    [MemberData(nameof(DifferentWindows))]
    public void WindowsThatDifferAreNotEqual(string difference, WindowNode other)
    {
        WindowNode window = new("main", Stack("root", "a"), [Modal("m"), Modal("n")]);

        Assert.False(window.Equals(other), difference);
        Assert.False(other.Equals(window), difference);
        Assert.False(window == other, difference);
        Assert.True(window != other, difference);
    }

    // Unequal windows may share a hash code, so this counts the distinct codes of ten windows that differ in one
    // thing rather than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnTheIdTheRootAndEveryModal()
    {
        var byId = new HashSet<int>();
        var byRoot = new HashSet<int>();
        var byFirstModal = new HashSet<int>();
        var byMiddleModal = new HashSet<int>();
        var byLastModal = new HashSet<int>();
        StackNode root = Stack("root", "a");
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byId.Add(new WindowNode("main-" + text, root, [Modal("a")]).GetHashCode());
            byRoot.Add(new WindowNode("main", Stack("root", "a-" + text), [Modal("a")]).GetHashCode());
            byFirstModal.Add(new WindowNode("main", root, [Modal("a-" + text), Modal("b"), Modal("c")]).GetHashCode());
            byMiddleModal.Add(new WindowNode("main", root, [Modal("a"), Modal("b-" + text), Modal("c")]).GetHashCode());
            byLastModal.Add(new WindowNode("main", root, [Modal("a"), Modal("b"), Modal("c-" + text)]).GetHashCode());
        }

        Assert.True(byId.Count > 1);
        Assert.True(byRoot.Count > 1);
        Assert.True(byFirstModal.Count > 1);
        Assert.True(byMiddleModal.Count > 1);
        Assert.True(byLastModal.Count > 1);
    }

    [Fact]
    public void AWindowEqualsItselfAndNotNullOrAnotherType()
    {
        WindowNode window = new("main", Stack("root", "a"));
        WindowNode same = window;
        WindowNode? none = null;

        Assert.True(window.Equals(same));
        Assert.True(window == same);
        Assert.False(window.Equals((WindowNode?)null));
        Assert.False(window.Equals((object?)null));
        Assert.False(window.Equals("main"));
        Assert.False(window.Equals(window.Root));
        Assert.True(none == null);
        Assert.False(window == none);
        Assert.False(none == window);
        Assert.True(window != none);
    }

    // A window is held by the state, not by a branch, a column or a modal, and the types say so.
    [Fact]
    public void AWindowIsNotANavigationNode()
    {
        Assert.False(typeof(NavigationNode).IsAssignableFrom(typeof(WindowNode)));
        Assert.True(typeof(WindowNode).IsSealed);
    }

    [Fact]
    public void ToStringDoesNotShowTheIdTheRootOrTheModals()
    {
        WindowNode window = new(SecretId, Stack(SecretId, SecretId), [Modal(SecretId)]);

        Assert.Equal("AdamE.AppNav.State.WindowNode", window.ToString());
    }

    // Hands out its items like any collection, and keeps every array that CopyTo is given.
    private sealed class KeepingCollection(ModalNode[] items) : ICollection<ModalNode>
    {
        public List<ModalNode?[]> Kept { get; } = [];

        public int Count => items.Length;

        public bool IsReadOnly => true;

        public void CopyTo(ModalNode[] array, int arrayIndex)
        {
            Kept.Add(array);
            items.CopyTo(array, arrayIndex);
        }

        public IEnumerator<ModalNode> GetEnumerator()
        {
            return ((IEnumerable<ModalNode>)items).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public bool Contains(ModalNode item)
        {
            return Array.IndexOf(items, item) >= 0;
        }

        public void Add(ModalNode item)
        {
            throw new NotSupportedException();
        }

        public void Clear()
        {
            throw new NotSupportedException();
        }

        public bool Remove(ModalNode item)
        {
            throw new NotSupportedException();
        }
    }

    private static RouteEntry Entry(string id)
    {
        return new RouteEntry(id, new ProductRoute("42"));
    }

    private static StackNode Stack(string id, params string[] entryIds)
    {
        return new StackNode(id, entryIds.Select(Entry));
    }

    private static ModalNode Modal(string id)
    {
        return new ModalNode(id, Entry(id + "-entry"));
    }
}
