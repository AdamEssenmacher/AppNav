using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Presentation;

public sealed class NavigationTopologyMatchTests
{
    private const string Secret = "secret-7f3a";

    private const string MoreWindows = "The state has more than one window. The topology declares one window.";

    private const string OtherWindow = "The window of the state is not the window the topology declares.";

    private const string OtherRoot = "The root of the window is not the stack the topology declares.";

    private const string TooDeep = "The stack has more entries than the presenter shows.";

    private const string MoreModals =
        "The window shows more than one modal. The topology allows one modal at a time.";

    private const string NotDeclared = "The modal is not declared in the topology.";

    private const string HasContent =
        "The modal has content of its own. A modal of the topology shows its route entry alone.";

    private const string NotOverRoot =
        "The modal is declared over the root entry alone, and the stack holds more than its root entry.";

    private const string NotOverOwner =
        "The modal is declared over its owner entry, and the entry it belongs to is not the top of the stack, or " +
        "it names no owner.";

    private static readonly RouteMetadataKey<string> Owner = new("owner");
    private static readonly NavigationTopologySupport Eight = new(8);

    // A state of one window whose root is the declared stack has the shape, and its parts are those of the state.
    [Fact]
    public void AStateOfTheDeclaredWindowAndStackIsMatched()
    {
        NavigationState state = State(Stack("home", "question-7"));

        NavigationTopologyMatch? match = Quiz().Match(state, Eight);

        Assert.NotNull(match);
        Assert.Same(state.Windows[0], match.Window);
        Assert.Same(state.Windows[0].Root, match.Stack);
        Assert.Null(match.Modal);
        Assert.Null(match.ModalOwnerEntryId);
    }

    // A state with no window shows nothing, and has no shape to check: there is no match, and no refusal.
    [Fact]
    public void AStateWithNoWindowHasNoMatch()
    {
        Assert.Null(Quiz().Match(NavigationState.Empty, Eight));
        Assert.Null(Quiz().Match(NavigationState.Empty, new NavigationTopologySupport(1)));
    }

    [Fact]
    public void TheArgumentsOfAMatchAreCheckedInOrder()
    {
        NavigationTopology topology = Quiz();

        Assert.Equal("state", Assert.Throws<ArgumentNullException>(() => topology.Match(null!, null!)).ParamName);
        Assert.Equal(
            "support",
            Assert.Throws<ArgumentNullException>(() => topology.Match(NavigationState.Empty, null!)).ParamName);
    }

    // The state has one window, which is the declared one. Window ids are compared ordinally and case-sensitively.
    [Theory]
    [InlineData("two windows", MoreWindows)]
    [InlineData("another window", OtherWindow)]
    [InlineData("a window id in another case", OtherWindow)]
    public void AStateOfOtherWindowsIsRefused(string which, string message)
    {
        NavigationState state = which switch
        {
            "two windows" => new NavigationState(
                [new WindowNode("main", Stack("home")), new WindowNode("second", Stack("other"))]),
            "another window" => new NavigationState([new WindowNode("second", Stack("home"))]),
            _ => new NavigationState([new WindowNode("MAIN", Stack("home"))]),
        };

        NotSupportedException exception = Assert.Throws<NotSupportedException>(() => Quiz().Match(state, Eight));

        Assert.Equal(message, exception.Message);
    }

    // The root of the window is the declared stack: not nothing, not a node of another kind, and not a stack with
    // another id.
    [Theory]
    [InlineData("no root")]
    [InlineData("a branch host")]
    [InlineData("a split")]
    [InlineData("another stack")]
    [InlineData("a stack id in another case")]
    public void AWindowWithAnotherRootIsRefused(string which)
    {
        NavigationNode? root = which switch
        {
            "no root" => null,
            "a branch host" => new BranchHostNode("root", [new NavigationBranch("one", Stack("home"))], "one"),
            "a split" => new SplitNode("root", Stack("home")),
            "another stack" => new StackNode("other", [Entry("home")]),
            _ => new StackNode("ROOT", [Entry("home")]),
        };

        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => Quiz().Match(new NavigationState([new WindowNode("main", root)]), Eight));

        Assert.Equal(OtherRoot, exception.Message);
    }

    // The stack has no more entries than the presenter shows: as many is matched, and one more is refused.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AStackDeeperThanThePresenterShowsIsRefused(int maxStackEntries)
    {
        var support = new NavigationTopologySupport(maxStackEntries);
        string[] ids = [.. Enumerable.Range(0, maxStackEntries).Select(i => $"entry-{i}")];

        NavigationTopologyMatch? match = Quiz().Match(State(Stack(ids)), support);
        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => Quiz().Match(State(Stack([.. ids, "one-more"])), support));

        Assert.NotNull(match);
        Assert.Equal(maxStackEntries, match.Stack.Entries.Count);
        Assert.Equal(TooDeep, exception.Message);
    }

    // A modal declared over any entry stands whatever the stack holds. The parts of the match are those of the
    // state, the same ones, with a modal as without.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AModalOverAnyEntryIsMatchedWhateverTheStackHolds(int entries)
    {
        ModalNode help = new("help", Entry("help-1"));
        string[] ids = [.. Enumerable.Range(0, entries).Select(i => $"entry-{i}")];
        NavigationState state = State(Stack(ids), help);

        NavigationTopologyMatch? match = Quiz().Match(state, Eight);

        Assert.NotNull(match);
        Assert.Same(state.Windows[0], match.Window);
        Assert.Same(state.Windows[0].Root, match.Stack);
        Assert.Same(help, match.Modal);
        Assert.Null(match.ModalOwnerEntryId);
    }

    // A modal declared over the root entry alone stands only while the stack holds its root entry alone.
    [Fact]
    public void AModalOverTheRootStandsOnlyWhileTheStackHoldsItsRootAlone()
    {
        ModalNode scanner = new("scanner", Entry("scanner-1"));

        NavigationTopologyMatch? match = Quiz().Match(State(Stack("home"), scanner), Eight);
        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => Quiz().Match(State(Stack("home", "question-7"), scanner), Eight));

        Assert.NotNull(match);
        Assert.Same(scanner, match.Modal);
        Assert.Null(match.ModalOwnerEntryId);
        Assert.Equal(NotOverRoot, exception.Message);
    }

    // A modal declared over its owner entry stands only while the entry it belongs to is the top of the stack. The
    // match has the id of that entry.
    [Fact]
    public void AnOwnedModalStandsOnlyWhileItsOwnerIsTheTopOfTheStack()
    {
        ModalNode answer = new("answer", Owned("answer-7", "question-7"));

        NavigationTopologyMatch? match = Quiz().Match(State(Stack("home", "question-7"), answer), Eight);
        NotSupportedException under = Assert.Throws<NotSupportedException>(
            () => Quiz().Match(State(Stack("home", "question-7", "question-8"), answer), Eight));
        NotSupportedException gone = Assert.Throws<NotSupportedException>(
            () => Quiz().Match(State(Stack("home"), answer), Eight));

        Assert.NotNull(match);
        Assert.Same(answer, match.Modal);
        Assert.Equal("question-7", match.ModalOwnerEntryId);
        Assert.Equal(NotOverOwner, under.Message);
        Assert.Equal(NotOverOwner, gone.Message);
    }

    // A modal that names no owner belongs to no entry, and may stand over none. The owner is compared with the id
    // of the top entry ordinally and case-sensitively.
    [Theory]
    [InlineData(null)]
    [InlineData("QUESTION-7")]
    [InlineData("")]
    public void AnOwnedModalWithNoOwnerOrAnotherIsRefused(string? owner)
    {
        RouteEntry entry = owner is null ? Entry("answer-7") : Owned("answer-7", owner);

        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => Quiz().Match(State(Stack("home", "question-7"), new ModalNode("answer", entry)), Eight));

        Assert.Equal(NotOverOwner, exception.Message);
    }

    // The function of an owned modal is given the modal's own route entry, once, and only for a modal of that
    // declaration.
    [Fact]
    public void TheOwnerFunctionIsGivenTheRouteEntryOfTheModal()
    {
        var given = new List<RouteEntry>();
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("help", NavigationModalPlacement.OverAnyEntry)
            .WithOwnedModal(
                "answer",
                entry =>
                {
                    given.Add(entry);
                    return "question-7";
                });
        RouteEntry sheet = Entry("answer-7");

        topology.Match(State(Stack("home", "question-7"), new ModalNode("help", Entry("help-1"))), Eight);
        topology.Match(State(Stack("home", "question-7"), new ModalNode("answer", sheet)), Eight);

        Assert.Same(sheet, Assert.Single(given));
    }

    // The window shows at most one modal, which the topology declares and which has no content of its own. Modal
    // ids are compared ordinally and case-sensitively.
    [Theory]
    [InlineData("two modals", MoreModals)]
    [InlineData("a modal that is not declared", NotDeclared)]
    [InlineData("a modal id in another case", NotDeclared)]
    [InlineData("a modal with content", HasContent)]
    public void AWindowWithOtherModalsIsRefused(string which, string message)
    {
        ModalNode[] modals = which switch
        {
            "two modals" => [new ModalNode("help", Entry("help-1")), new ModalNode("scanner", Entry("scanner-1"))],
            "a modal that is not declared" => [new ModalNode("settings", Entry("settings-1"))],
            "a modal id in another case" => [new ModalNode("HELP", Entry("help-1"))],
            _ => [new ModalNode("help", Entry("help-1"), new StackNode("help-stack", [Entry("help-2")]))],
        };

        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => Quiz().Match(State(Stack("home"), modals), Eight));

        Assert.Equal(message, exception.Message);
    }

    // The checks are made in order, and the first that fails is the one that is reported: the windows, the window,
    // its root, the depth of the stack, the number of modals, whether the modal is declared, its content, its
    // placement.
    [Fact]
    public void TheFirstRuleThatAStateBreaksIsTheOneThatIsReported()
    {
        NavigationTopology topology = Quiz();
        var one = new NavigationTopologySupport(1);
        ModalNode undeclaredWithContent = new("settings", Entry("s-1"), new StackNode("s", [Entry("s-2")]));
        ModalNode scannerWithContent = new("scanner", Entry("s-1"), new StackNode("s", [Entry("s-2")]));
        ModalNode help = new("help", Entry("help-1"));

        string Refusal(NavigationState state) =>
            Assert.Throws<NotSupportedException>(() => topology.Match(state, one)).Message;

        Assert.Equal(
            MoreWindows,
            Refusal(new NavigationState([new WindowNode("second", null), new WindowNode("third", null)])));
        Assert.Equal(OtherWindow, Refusal(new NavigationState([new WindowNode("second", null)])));
        Assert.Equal(
            OtherRoot,
            Refusal(new NavigationState([new WindowNode("main", new StackNode("other", [Entry("a"), Entry("b")]))])));
        Assert.Equal(TooDeep, Refusal(State(Stack("a", "b"), help, undeclaredWithContent)));
        Assert.Equal(MoreModals, Refusal(State(Stack("a"), undeclaredWithContent, help)));
        Assert.Equal(NotDeclared, Refusal(State(Stack("a"), undeclaredWithContent)));
        Assert.Equal(
            HasContent,
            Assert.Throws<NotSupportedException>(
                () => topology.Match(State(Stack("a", "b"), scannerWithContent), Eight)).Message);
    }

    // The messages of the refusals contain no id and no part of a route.
    [Fact]
    public void TheMessagesOfTheRefusalsContainNoId()
    {
        NavigationTopology topology = new NavigationTopology(Secret, Secret)
            .WithModal(Secret, NavigationModalPlacement.OverRoot)
            .WithOwnedModal($"{Secret}-owned", _ => Secret);
        RouteEntry entry = new(Secret, new PageRoute(Secret));
        var stack = new StackNode(Secret, [entry, new RouteEntry($"{Secret}-2", new PageRoute(Secret))]);
        RouteEntry sheet = new($"{Secret}-3", new PageRoute(Secret));
        NavigationState[] states =
        [
            new([new WindowNode($"{Secret}-other", stack)]),
            new([new WindowNode(Secret, new StackNode($"{Secret}-other", [entry]))]),
            new([new WindowNode(Secret, stack, [new ModalNode(Secret, sheet)])]),
            new([new WindowNode(Secret, stack, [new ModalNode($"{Secret}-owned", sheet)])]),
            new([new WindowNode(Secret, stack, [new ModalNode($"{Secret}-none", sheet)])]),
        ];

        Assert.All(
            states,
            state => Assert.DoesNotContain(
                Secret,
                Assert.Throws<NotSupportedException>(() => topology.Match(state, Eight)).Message,
                StringComparison.Ordinal));
    }

    // An exception from the function of an owned modal is not the topology's: it comes out unchanged.
    [Fact]
    public void AnExceptionFromAnOwnerFunctionComesOutUnchanged()
    {
        var thrown = new InvalidTimeZoneException("owner");
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithOwnedModal("answer", _ => throw thrown);
        ModalNode answer = new("answer", Entry("answer-7"));

        Assert.Same(
            thrown,
            Assert.Throws<InvalidTimeZoneException>(() => topology.Match(State(Stack("home"), answer), Eight)));
        Assert.Same(thrown, Assert.Throws<InvalidTimeZoneException>(() => topology.OwnerEntryIdOf(answer)));
    }

    // The owner of a modal is what the function of its declaration returns for its route entry. A modal that the
    // topology does not declare, or declares with another placement, has none, and no function is called for it.
    [Fact]
    public void TheOwnerOfAModalIsReadFromItsDeclaration()
    {
        NavigationTopology topology = Quiz();

        Assert.Equal("question-7", topology.OwnerEntryIdOf(new ModalNode("answer", Owned("answer-7", "question-7"))));
        Assert.Null(topology.OwnerEntryIdOf(new ModalNode("answer", Entry("answer-7"))));
        Assert.Null(topology.OwnerEntryIdOf(new ModalNode("help", Owned("help-1", "question-7"))));
        Assert.Null(topology.OwnerEntryIdOf(new ModalNode("settings", Owned("settings-1", "question-7"))));
        Assert.Null(topology.OwnerEntryIdOf(new ModalNode("ANSWER", Owned("answer-7", "question-7"))));
        Assert.Equal(
            "modal", Assert.Throws<ArgumentNullException>(() => topology.OwnerEntryIdOf(null!)).ParamName);
    }

    // The function of an owned modal is called once for a modal of its declaration, and not at all for a modal that
    // the topology does not declare or declares with another placement.
    [Fact]
    public void TheOwnerFunctionIsCalledOnlyForAModalOfItsDeclaration()
    {
        var calls = 0;
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("help", NavigationModalPlacement.OverAnyEntry)
            .WithOwnedModal(
                "answer",
                _ =>
                {
                    calls++;
                    return "question-7";
                });

        string? help = topology.OwnerEntryIdOf(new ModalNode("help", Entry("help-1")));
        string? undeclared = topology.OwnerEntryIdOf(new ModalNode("settings", Entry("settings-1")));
        int callsForOthers = calls;
        string? answer = topology.OwnerEntryIdOf(new ModalNode("answer", Entry("answer-7")));

        Assert.Null(help);
        Assert.Null(undeclared);
        Assert.Equal(0, callsForOthers);
        Assert.Equal("question-7", answer);
        Assert.Equal(1, calls);
    }

    // A match is compared by reference, and prints nothing it holds.
    [Fact]
    public void AMatchIsComparedByReferenceAndPrintsOnlyItsTypeName()
    {
        NavigationState state = State(Stack("home"));

        NavigationTopologyMatch? first = Quiz().Match(state, Eight);
        NavigationTopologyMatch? second = Quiz().Match(state, Eight);

        Assert.NotNull(first);
        Assert.NotEqual(first, second);
        Assert.Equal("AdamE.AppNav.Presentation.NavigationTopologyMatch", first.ToString());
    }

    // A topology for an app of quizzes: a scanner over the first screen only, help over anything, and an answer
    // sheet over the question it belongs to, which the metadata of its entry names.
    private static NavigationTopology Quiz()
    {
        return new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot)
            .WithModal("help", NavigationModalPlacement.OverAnyEntry)
            .WithOwnedModal("answer", entry => entry.Metadata.TryGet(Owner, out string? id) ? id : null);
    }

    private static NavigationState State(StackNode stack, params ModalNode[] modals)
    {
        return new NavigationState([new WindowNode("main", stack, modals)]);
    }

    private static StackNode Stack(params string[] ids)
    {
        return new StackNode("root", ids.Select(Entry));
    }

    private static RouteEntry Entry(string id)
    {
        return new RouteEntry(id, new PageRoute(id));
    }

    private static RouteEntry Owned(string id, string owner)
    {
        return new RouteEntry(id, new PageRoute(id), RouteMetadata.Empty.With(Owner, owner));
    }

    private sealed record PageRoute(string Name) : AppRoute;
}
