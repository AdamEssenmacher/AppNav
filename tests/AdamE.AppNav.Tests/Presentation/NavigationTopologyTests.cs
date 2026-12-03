using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Presentation;

public sealed class NavigationTopologyTests
{
    private const string Secret = "secret-7f3a";

    [Fact]
    public void ATopologyHasTheIdsOfItsWindowAndItsStackAndNoModals()
    {
        var topology = new NavigationTopology(" main ", "\troot-stack ");

        Assert.Equal(" main ", topology.WindowId);
        Assert.Equal("\troot-stack ", topology.StackId);
        Assert.Empty(topology.Modals);
        Assert.False(topology.Modals is IDictionary<string, NavigationModalDeclaration>);
        Assert.False(topology.Modals is Dictionary<string, NavigationModalDeclaration>);
    }

    [Theory]
    [InlineData(null, "stack", "windowId", typeof(ArgumentNullException))]
    [InlineData("", "stack", "windowId", typeof(ArgumentException))]
    [InlineData(" \t", "stack", "windowId", typeof(ArgumentException))]
    [InlineData("main", null, "stackId", typeof(ArgumentNullException))]
    [InlineData("main", "", "stackId", typeof(ArgumentException))]
    [InlineData("main", " ", "stackId", typeof(ArgumentException))]
    [InlineData(null, null, "windowId", typeof(ArgumentNullException))]
    [InlineData(" ", null, "windowId", typeof(ArgumentException))]
    public void AnIdThatIsMissingOrBlankIsRejectedTheWindowIdFirst(
        string? windowId, string? stackId, string paramName, Type exceptionType)
    {
        Exception exception = Assert.Throws(exceptionType, () => new NavigationTopology(windowId!, stackId!));

        Assert.Equal(paramName, ((ArgumentException)exception).ParamName);
    }

    // Declaring a modal returns a new topology with it, and leaves the topology it was declared on as it was.
    [Theory]
    [InlineData(NavigationModalPlacement.OverRoot)]
    [InlineData(NavigationModalPlacement.OverAnyEntry)]
    public void AModalIsDeclaredOnANewTopology(NavigationModalPlacement placement)
    {
        var topology = new NavigationTopology("main", "root");

        NavigationTopology declared = topology.WithModal("scanner", placement);

        Assert.NotSame(topology, declared);
        Assert.Empty(topology.Modals);
        Assert.Equal("main", declared.WindowId);
        Assert.Equal("root", declared.StackId);
        NavigationModalDeclaration declaration = Assert.Single(declared.Modals).Value;
        Assert.Same(declaration, declared.Modals["scanner"]);
        Assert.Equal(placement, declaration.Placement);
        Assert.Null(declaration.OwnerEntryId);
    }

    // A modal that belongs to an entry of the stack is declared with the function that says which entry, and its
    // placement is over its owner entry.
    [Fact]
    public void AnOwnedModalIsDeclaredWithItsFunction()
    {
        Func<RouteEntry, string?> owner = entry => entry.Id;
        var topology = new NavigationTopology("main", "root");

        NavigationTopology declared = topology.WithOwnedModal("answer", owner);

        Assert.Empty(topology.Modals);
        NavigationModalDeclaration declaration = declared.Modals["answer"];
        Assert.Equal(NavigationModalPlacement.OverOwnerEntry, declaration.Placement);
        Assert.Same(owner, declaration.OwnerEntryId);
    }

    // Each declaration adds to those before it, which keep their declarations, the same ones.
    [Fact]
    public void ATopologyKeepsTheModalsThatWereDeclaredBefore()
    {
        NavigationTopology one = new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot);
        NavigationTopology two = one.WithOwnedModal("answer", _ => null);
        NavigationTopology three = two.WithModal("help", NavigationModalPlacement.OverAnyEntry);

        Assert.Equal(["scanner"], one.Modals.Keys);
        Assert.Equal(["answer", "scanner"], two.Modals.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["answer", "help", "scanner"], three.Modals.Keys.Order(StringComparer.Ordinal));
        Assert.Same(one.Modals["scanner"], three.Modals["scanner"]);
        Assert.Same(two.Modals["answer"], three.Modals["answer"]);
        Assert.Equal(3, three.Modals.Count);
    }

    // Ids are compared ordinally and case-sensitively, and kept exactly as given: an id that differs only in case or
    // in white space is another modal, and is looked up only as it was declared.
    [Fact]
    public void ModalIdsThatDifferOnlyInCaseOrWhiteSpaceAreDifferentModals()
    {
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot)
            .WithModal("SCANNER", NavigationModalPlacement.OverAnyEntry)
            .WithModal(" scanner", NavigationModalPlacement.OverAnyEntry);

        Assert.Equal(3, topology.Modals.Count);
        Assert.Equal(NavigationModalPlacement.OverRoot, topology.Modals["scanner"].Placement);
        Assert.Equal(NavigationModalPlacement.OverAnyEntry, topology.Modals["SCANNER"].Placement);
        Assert.True(topology.Modals.ContainsKey(" scanner"));
        Assert.False(topology.Modals.ContainsKey("Scanner"));
        Assert.False(topology.Modals.TryGetValue("scanner ", out _));
    }

    // The same id can be given to the window, the stack and a modal, as in a state.
    [Fact]
    public void TheWindowTheStackAndAModalCanHaveTheSameId()
    {
        NavigationTopology topology = new NavigationTopology("main", "main")
            .WithModal("main", NavigationModalPlacement.OverAnyEntry);

        Assert.Equal(topology.WindowId, topology.StackId);
        Assert.True(topology.Modals.ContainsKey("main"));
    }

    // Ids are compared ordinally, not by the rules of a language: two ids that a culture takes for the same text,
    // as a letter with an accent written as one character and as two, are two modals, in a topology that already
    // declares others as well.
    [Fact]
    public void ModalIdsAreComparedOrdinallyAndNotByCulture()
    {
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("caf\u00e9", NavigationModalPlacement.OverRoot)
            .WithModal("cafe\u0301", NavigationModalPlacement.OverAnyEntry)
            .WithOwnedModal("caf\u00e9\u00ad", _ => null);

        Assert.Equal(3, topology.Modals.Count);
        Assert.Equal(NavigationModalPlacement.OverRoot, topology.Modals["caf\u00e9"].Placement);
        Assert.Equal(NavigationModalPlacement.OverAnyEntry, topology.Modals["cafe\u0301"].Placement);
        Assert.False(topology.Modals.ContainsKey("cafe"));
    }

    // The modals are a read-only dictionary, which behaves as one: an id that is not declared is not found, and the
    // indexer throws for it.
    [Fact]
    public void AnIdThatIsNotDeclaredIsNotFound()
    {
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot);

        Assert.False(topology.Modals.TryGetValue("help", out NavigationModalDeclaration? declaration));
        Assert.Null(declaration);
        Assert.Throws<KeyNotFoundException>(() => topology.Modals["help"]);
    }

    // A declaration and a support print nothing they hold, and a declaration is compared by reference.
    [Fact]
    public void ADeclarationAndASupportPrintOnlyTheirTypeNames()
    {
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("one", NavigationModalPlacement.OverRoot)
            .WithModal("two", NavigationModalPlacement.OverRoot);

        Assert.Equal(
            "AdamE.AppNav.Presentation.NavigationModalDeclaration", topology.Modals["one"].ToString());
        Assert.NotEqual(topology.Modals["one"], topology.Modals["two"]);
        Assert.Equal(
            "AdamE.AppNav.Presentation.NavigationTopologySupport", new NavigationTopologySupport(3).ToString());
    }

    // The checks of WithModal are made in order: the id for null and white space, the placement, whether the id is
    // already declared.
    [Fact]
    public void TheArgumentsOfAModalAreCheckedInOrder()
    {
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot);
        var undefined = (NavigationModalPlacement)3;

        Assert.Equal(
            "modalId", Assert.Throws<ArgumentNullException>(() => topology.WithModal(null!, undefined)).ParamName);
        Assert.Equal("modalId", Assert.Throws<ArgumentException>(() => topology.WithModal(" ", undefined)).ParamName);
        ArgumentOutOfRangeException notAPlacement = Assert.Throws<ArgumentOutOfRangeException>(
            () => topology.WithModal("scanner", undefined));
        ArgumentException needsAFunction = Assert.Throws<ArgumentException>(
            () => topology.WithModal("scanner", NavigationModalPlacement.OverOwnerEntry));
        ArgumentException declared = Assert.Throws<ArgumentException>(
            () => topology.WithModal("scanner", NavigationModalPlacement.OverAnyEntry));

        Assert.Equal("placement", notAPlacement.ParamName);
        Assert.Equal(undefined, notAPlacement.ActualValue);
        Assert.Equal("placement", needsAFunction.ParamName);
        Assert.StartsWith(
            "A modal over its owner entry needs the function that says which entry a modal belongs to: declare it " +
            "with WithOwnedModal.",
            needsAFunction.Message,
            StringComparison.Ordinal);
        Assert.Equal("modalId", declared.ParamName);
        Assert.Equal(
            "placement",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => topology.WithModal("other", (NavigationModalPlacement)(-1))).ParamName);
        Assert.Equal(NavigationModalPlacement.OverRoot, Assert.Single(topology.Modals).Value.Placement);
    }

    // The checks of WithOwnedModal are made in order: the id for null and white space, the function for null, whether
    // the id is already declared, by either method.
    [Fact]
    public void TheArgumentsOfAnOwnedModalAreCheckedInOrder()
    {
        NavigationTopology topology = new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot)
            .WithOwnedModal("answer", _ => null);

        Assert.Equal(
            "modalId", Assert.Throws<ArgumentNullException>(() => topology.WithOwnedModal(null!, null!)).ParamName);
        Assert.Equal(
            "modalId", Assert.Throws<ArgumentException>(() => topology.WithOwnedModal("\t", null!)).ParamName);
        Assert.Equal(
            "ownerEntryId",
            Assert.Throws<ArgumentNullException>(() => topology.WithOwnedModal("scanner", null!)).ParamName);
        Assert.Equal(
            "modalId", Assert.Throws<ArgumentException>(() => topology.WithOwnedModal("scanner", _ => null)).ParamName);
        Assert.Equal(
            "modalId", Assert.Throws<ArgumentException>(() => topology.WithOwnedModal("answer", _ => null)).ParamName);
        Assert.Equal(
            "modalId",
            Assert.Throws<ArgumentException>(
                () => topology.WithModal("answer", NavigationModalPlacement.OverRoot)).ParamName);
        Assert.Equal(2, topology.Modals.Count);
    }

    // The messages of the exceptions a topology raises contain no id.
    [Fact]
    public void TheMessagesOfATopologyContainNoId()
    {
        NavigationTopology topology = new NavigationTopology(Secret, Secret)
            .WithModal(Secret, NavigationModalPlacement.OverRoot);

        ArgumentException declared = Assert.Throws<ArgumentException>(
            () => topology.WithModal(Secret, NavigationModalPlacement.OverAnyEntry));
        ArgumentException owned = Assert.Throws<ArgumentException>(() => topology.WithOwnedModal(Secret, _ => Secret));
        ArgumentOutOfRangeException placement = Assert.Throws<ArgumentOutOfRangeException>(
            () => topology.WithModal(Secret, (NavigationModalPlacement)99));
        ArgumentException needsAFunction = Assert.Throws<ArgumentException>(
            () => topology.WithModal(Secret, NavigationModalPlacement.OverOwnerEntry));

        Assert.StartsWith(
            "A modal with this id is already declared in this topology. Ids are compared ordinally and " +
            "case-sensitively.",
            declared.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, declared.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, owned.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, placement.Message, StringComparison.Ordinal);
        Assert.Contains("99", placement.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, needsAFunction.Message, StringComparison.Ordinal);
    }

    // The modals of a topology cannot be changed through what it hands out, and a topology is compared by reference.
    [Fact]
    public void TheModalsOfATopologyAreReadOnlyAndATopologyIsComparedByReference()
    {
        NavigationTopology first = new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot);
        NavigationTopology second = new NavigationTopology("main", "root")
            .WithModal("scanner", NavigationModalPlacement.OverRoot);

        Assert.False(first.Modals is IDictionary<string, NavigationModalDeclaration>);
        Assert.False(first.Modals is Dictionary<string, NavigationModalDeclaration>);
        Assert.NotEqual(first, second);
        Assert.True(first.Equals(first));
        Assert.Equal("AdamE.AppNav.Presentation.NavigationTopology", first.ToString());
    }

    [Theory]
    [InlineData(NavigationModalPlacement.OverRoot, 0)]
    [InlineData(NavigationModalPlacement.OverAnyEntry, 1)]
    [InlineData(NavigationModalPlacement.OverOwnerEntry, 2)]
    public void TheNumbersOfThePlacementsAreFixed(NavigationModalPlacement placement, int number)
    {
        Assert.Equal(number, (int)placement);
        Assert.Equal(3, Enum.GetValues<NavigationModalPlacement>().Length);
        Assert.Equal(NavigationModalPlacement.OverRoot, default(NavigationModalPlacement));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(64)]
    [InlineData(int.MaxValue)]
    public void ASupportHasTheDepthOfTheDeepestStack(int maxStackEntries)
    {
        Assert.Equal(maxStackEntries, new NavigationTopologySupport(maxStackEntries).MaxStackEntries);
    }

    // A stack always holds its root entry, so a presenter shows a stack of at least one entry.
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void ASupportForAStackOfNoEntriesIsRejected(int maxStackEntries)
    {
        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => new NavigationTopologySupport(maxStackEntries));

        Assert.Equal("maxStackEntries", exception.ParamName);
        Assert.Equal(maxStackEntries, exception.ActualValue);
        Assert.StartsWith(
            "A presenter shows a stack of at least one entry: a stack always holds its root entry.",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ASupportIsComparedByReference()
    {
        var first = new NavigationTopologySupport(3);

        Assert.NotEqual(first, new NavigationTopologySupport(3));
        Assert.True(first.Equals(first));
    }
}
