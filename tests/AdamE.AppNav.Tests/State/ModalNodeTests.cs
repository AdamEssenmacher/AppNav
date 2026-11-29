using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class ModalNodeTests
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
    public void AModalWithoutContentKeepsItsIdAndItsRouteEntry()
    {
        RouteEntry entry = Entry("scanner");

        ModalNode modal = new("scanner-modal", entry);

        Assert.Equal("scanner-modal", modal.Id);
        Assert.Same(entry, modal.RouteEntry);
        Assert.Null(modal.Content);
    }

    [Fact]
    public void AModalWithContentKeepsItsRouteEntryAndItsContent()
    {
        RouteEntry owner = Entry("checkout");
        StackNode steps = Stack("steps", "cart", "payment");

        ModalNode modal = new("checkout-modal", owner, steps);

        Assert.Same(owner, modal.RouteEntry);
        Assert.Same(steps, modal.Content);
    }

    [Fact]
    public void NullContentGivesAModalWithoutContent()
    {
        ModalNode modal = new("scanner-modal", Entry("scanner"), null);

        Assert.Null(modal.Content);
        Assert.Equal(new ModalNode("scanner-modal", Entry("scanner")), modal);
    }

    [Fact]
    public void TheContentCanBeABranchHost()
    {
        BranchHostNode tabs = Host("tabs", Stack("a", "x"));

        ModalNode modal = new("settings-modal", Entry("settings"), tabs);

        Assert.Same(tabs, modal.Content);
    }

    [Theory]
    [InlineData(" modal")]
    [InlineData("modal ")]
    [InlineData("\tModal\n")]
    public void TheIdIsKeptAsGiven(string id)
    {
        ModalNode modal = new(id, Entry("a"));

        Assert.Equal(id, modal.Id);
    }

    [Fact]
    public void ANullIdThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new ModalNode(null!, Entry("a")));

        Assert.Equal("id", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankIds))]
    public void ABlankIdThrows(string id)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new ModalNode(id, Entry("a")));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void ANullRouteEntryThrows()
    {
        Assert.Equal(
            "routeEntry",
            Assert.Throws<ArgumentNullException>(() => new ModalNode("modal", null!)).ParamName);
        Assert.Equal(
            "routeEntry",
            Assert.Throws<ArgumentNullException>(() => new ModalNode("modal", null!, Stack("s", "a"))).ParamName);
    }

    [Fact]
    public void TheContentCannotBeASplit()
    {
        SplitNode split = new(SecretId, Stack("list", "a"), Stack("detail", "b"));

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new ModalNode("modal", Entry("a"), split));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("content", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // The split is found however deep it is and wherever it is among the branches, selected or not.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TheContentCannotHoldASplitAtAnyDepth(int position)
    {
        SplitNode split = new("split", Stack("list", "a"));
        NavigationBranch[] branches =
        [
            new NavigationBranch("a", Stack("a", "x")),
            new NavigationBranch("b", Stack("b", "x")),
            new NavigationBranch("c", Stack("c", "x")),
        ];
        string selected = branches[(position + 1) % 3].Id;
        branches[position] = new NavigationBranch(branches[position].Id, split);
        BranchHostNode outer = Host("outer", new BranchHostNode("inner", branches, selected));

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new ModalNode("modal", Entry("a"), outer));

        Assert.Equal("content", exception.ParamName);
    }

    // The arguments are checked in order: the id, the route entry, the content.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        SplitNode split = new("split", Stack("list", "a"));

        Assert.Equal("id", Assert.Throws<ArgumentException>(() => new ModalNode(" ", null!, split)).ParamName);
        Assert.Equal(
            "routeEntry",
            Assert.Throws<ArgumentNullException>(() => new ModalNode("modal", null!, split)).ParamName);
    }

    // No message of the constructors contains an id. Each case breaks one rule with the secret id as every id it has.
    [Fact]
    public void NoMessageContainsAnId()
    {
        SplitNode split = new(SecretId, Stack(SecretId, SecretId));
        Func<ModalNode>[] broken =
        [
            () => new ModalNode(SecretId, Entry(SecretId), split),
            () => new ModalNode(SecretId, null!, Stack(SecretId, SecretId)),
            () => new ModalNode(SecretId, Entry(SecretId), Host(SecretId, split)),
        ];

        foreach (Func<ModalNode> make in broken)
        {
            ArgumentException exception = Assert.ThrowsAny<ArgumentException>(make);

            Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ModalsWithEqualContentAreEqual()
    {
        ModalNode left = new("modal", Entry("owner"), Stack("steps", "a", "b"));
        ModalNode right = new("modal", Entry("owner"), Stack("steps", "a", "b"));

        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.Equal(new ModalNode("modal", Entry("a")), new ModalNode("modal", Entry("a")));
        Assert.Equal(
            new ModalNode("modal", Entry("a")).GetHashCode(),
            new ModalNode("modal", Entry("a")).GetHashCode());
    }

    public static TheoryData<string, ModalNode> DifferentModals => new()
    {
        { "another id", new ModalNode("other", Entry("owner"), Stack("steps", "a")) },
        { "an id that differs in case", new ModalNode("Modal", Entry("owner"), Stack("steps", "a")) },
        { "an id that differs in white space", new ModalNode("modal ", Entry("owner"), Stack("steps", "a")) },
        { "another route entry", new ModalNode("modal", Entry("other"), Stack("steps", "a")) },
        { "other content", new ModalNode("modal", Entry("owner"), Stack("steps", "b")) },
        { "content of another type", new ModalNode("modal", Entry("owner"), Host("steps", Stack("s", "a"))) },
        { "no content", new ModalNode("modal", Entry("owner")) },
    };

    [Theory]
    [MemberData(nameof(DifferentModals))]
    public void ModalsThatDifferAreNotEqual(string difference, ModalNode other)
    {
        ModalNode modal = new("modal", Entry("owner"), Stack("steps", "a"));

        Assert.False(modal.Equals(other), difference);
        Assert.False(other.Equals(modal), difference);
        Assert.False(modal == other, difference);
        Assert.True(modal != other, difference);
    }

    // Unequal modals may share a hash code, so this counts the distinct codes of ten modals that differ in one thing
    // rather than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnTheIdTheRouteEntryAndTheContent()
    {
        var byId = new HashSet<int>();
        var byEntry = new HashSet<int>();
        var byContent = new HashSet<int>();
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byId.Add(new ModalNode("modal-" + text, Entry("owner"), Stack("steps", "a")).GetHashCode());
            byEntry.Add(new ModalNode("modal", Entry("owner-" + text), Stack("steps", "a")).GetHashCode());
            byContent.Add(new ModalNode("modal", Entry("owner"), Stack("steps", "a-" + text)).GetHashCode());
        }

        Assert.True(byId.Count > 1);
        Assert.True(byEntry.Count > 1);
        Assert.True(byContent.Count > 1);
    }

    [Fact]
    public void AModalEqualsItselfAndNotNullOrAnotherType()
    {
        ModalNode modal = new("modal", Entry("a"));
        ModalNode same = modal;
        ModalNode? none = null;

        Assert.True(modal.Equals(same));
        Assert.True(modal == same);
        Assert.False(modal.Equals((ModalNode?)null));
        Assert.False(modal.Equals((object?)null));
        Assert.False(modal.Equals("modal"));
        Assert.False(modal.Equals(modal.RouteEntry));
        Assert.True(none == null);
        Assert.False(modal == none);
        Assert.False(none == modal);
        Assert.True(modal != none);
    }

    // A modal is held by a window, not by a branch, a column or another modal, and the types say so: it is not a
    // navigation node, so it cannot be passed where content is taken.
    [Fact]
    public void AModalIsNotANavigationNode()
    {
        Assert.False(typeof(NavigationNode).IsAssignableFrom(typeof(ModalNode)));
        Assert.True(typeof(ModalNode).IsSealed);
    }

    [Fact]
    public void ToStringDoesNotShowTheIdTheRouteEntryOrTheContent()
    {
        ModalNode modal = new(SecretId, Entry(SecretId), Stack(SecretId, SecretId));

        Assert.Equal("AdamE.AppNav.State.ModalNode", modal.ToString());
    }

    private static RouteEntry Entry(string id)
    {
        return new RouteEntry(id, new ProductRoute("42"));
    }

    private static StackNode Stack(string id, params string[] entryIds)
    {
        return new StackNode(id, entryIds.Select(Entry));
    }

    private static BranchHostNode Host(string id, NavigationNode content)
    {
        return new BranchHostNode(id, [new NavigationBranch("only", content)], "only");
    }
}
