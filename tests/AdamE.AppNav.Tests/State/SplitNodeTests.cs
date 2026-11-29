using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class SplitNodeTests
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
    public void ASplitWithOnlyPrimaryContentHasNothingSelected()
    {
        StackNode list = Stack("list");

        SplitNode split = new("mail", list);

        Assert.Equal("mail", split.Id);
        Assert.Same(list, split.Primary);
        Assert.Null(split.Secondary);
        Assert.Equal(SplitColumn.Primary, split.CompactColumn);
    }

    [Fact]
    public void ASplitWithSecondaryContentHasTheSecondaryColumnAsItsCompactColumn()
    {
        StackNode list = Stack("list");
        StackNode detail = Stack("detail");

        SplitNode split = new("mail", list, detail);

        Assert.Same(list, split.Primary);
        Assert.Same(detail, split.Secondary);
        Assert.Equal(SplitColumn.Secondary, split.CompactColumn);
    }

    // Secondary content with the primary column as the compact column: shown beside the list when there is room, and
    // not at all when there is not.
    [Theory]
    [InlineData(SplitColumn.Primary)]
    [InlineData(SplitColumn.Secondary)]
    public void ASplitWithSecondaryContentKeepsTheCompactColumnGiven(SplitColumn compactColumn)
    {
        StackNode detail = Stack("detail");

        SplitNode split = new("mail", Stack("list"), detail, compactColumn);

        Assert.Same(detail, split.Secondary);
        Assert.Equal(compactColumn, split.CompactColumn);
    }

    [Fact]
    public void TheFourArgumentConstructorAcceptsNoSecondaryContentWithThePrimaryColumn()
    {
        SplitNode split = new("mail", Stack("list"), null, SplitColumn.Primary);

        Assert.Null(split.Secondary);
        Assert.Equal(new SplitNode("mail", Stack("list")), split);
    }

    [Fact]
    public void TheSecondaryColumnAsCompactColumnNeedsSecondaryContent()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new SplitNode("mail", Stack("list"), null, SplitColumn.Secondary));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.IsNotType<ArgumentOutOfRangeException>(exception);
        Assert.Equal("compactColumn", exception.ParamName);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public void ACompactColumnThatIsNotAColumnThrows(int value)
    {
        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => new SplitNode("mail", Stack("list"), Stack("detail"), (SplitColumn)value));

        Assert.Equal("compactColumn", exception.ParamName);
    }

    [Theory]
    [InlineData(" mail")]
    [InlineData("mail ")]
    [InlineData("\tMail\n")]
    public void TheIdIsKeptAsGiven(string id)
    {
        SplitNode split = new(id, Stack("list"));

        Assert.Equal(id, split.Id);
    }

    [Fact]
    public void ANullIdThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new SplitNode(null!, Stack("list")));

        Assert.Equal("id", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankIds))]
    public void ABlankIdThrows(string id)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new SplitNode(id, Stack("list")));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void NullPrimaryContentThrows()
    {
        Assert.Equal("primary", Assert.Throws<ArgumentNullException>(() => new SplitNode("mail", null!)).ParamName);
        Assert.Equal(
            "primary",
            Assert.Throws<ArgumentNullException>(() => new SplitNode("mail", null!, Stack("detail"))).ParamName);
        Assert.Equal(
            "primary",
            Assert.Throws<ArgumentNullException>(
                () => new SplitNode("mail", null!, Stack("detail"), SplitColumn.Secondary)).ParamName);
    }

    // The constructor that takes secondary content and no compact column is for a split with something selected, so
    // null there is a mistake; a split with nothing selected is made without it.
    [Fact]
    public void NullSecondaryContentThrowsInTheConstructorThatTakesNoCompactColumn()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new SplitNode("mail", Stack("list"), null!));

        Assert.Equal("secondary", exception.ParamName);
    }

    // The arguments are checked in order: the id, the primary content, the secondary content, the compact column.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        SplitNode inner = new("inner", Stack("list"));

        Assert.Equal("id", Assert.Throws<ArgumentException>(() => new SplitNode(" ", null!, null!)).ParamName);
        Assert.Equal(
            "id",
            Assert.Throws<ArgumentException>(() => new SplitNode(" ", null!, inner, (SplitColumn)9)).ParamName);
        Assert.Equal(
            "primary",
            Assert.Throws<ArgumentNullException>(() => new SplitNode("mail", null!, null!)).ParamName);
        Assert.Equal(
            "primary",
            Assert.Throws<ArgumentException>(() => new SplitNode("mail", inner, null!)).ParamName);
        Assert.Equal(
            "primary",
            Assert.Throws<ArgumentException>(() => new SplitNode("mail", inner, inner, (SplitColumn)9)).ParamName);
        Assert.Equal(
            "secondary",
            Assert.Throws<ArgumentException>(
                () => new SplitNode("mail", Stack("list"), inner, (SplitColumn)9)).ParamName);
        Assert.Equal(
            "compactColumn",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new SplitNode("mail", Stack("list"), null, (SplitColumn)9)).ParamName);
    }

    [Fact]
    public void AColumnCanHoldAStackOrABranchHost()
    {
        BranchHostNode tabs = Host("tabs", Stack("a"));
        StackNode detail = Stack("detail");

        SplitNode split = new("mail", tabs, detail);
        SplitNode reversed = new("mail", detail, tabs);

        Assert.Same(tabs, split.Primary);
        Assert.Same(tabs, reversed.Secondary);
    }

    // A split inside a branch is fine: each tab can have a split of its own.
    [Fact]
    public void ABranchCanHoldASplit()
    {
        SplitNode split = new("mail", Stack("list"), Stack("detail"));

        BranchHostNode tabs = Host("tabs", split);

        Assert.Same(split, tabs.SelectedBranch.Content);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AColumnCannotBeASplit(bool secondary)
    {
        SplitNode inner = new(SecretId, Stack("list"));

        ArgumentException exception = Assert.Throws<ArgumentException>(() => secondary
            ? new SplitNode("mail", Stack("list"), inner)
            : new SplitNode("mail", inner));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal(secondary ? "secondary" : "primary", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // The split is found however deep it is and wherever it is among the branches: in a branch that is not selected,
    // first, in the middle or last, of a host inside a branch of another.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public void AColumnCannotHoldASplitAtAnyDepth(bool secondary, int position)
    {
        SplitNode inner = new("inner", Stack("list"));
        NavigationBranch[] branches =
        [
            new NavigationBranch("a", Stack("a")),
            new NavigationBranch("b", Stack("b")),
            new NavigationBranch("c", Stack("c")),
        ];
        string selected = branches[(position + 1) % 3].Id;
        branches[position] = new NavigationBranch(branches[position].Id, inner);
        BranchHostNode innerHost = new("inner-tabs", branches, selected);
        BranchHostNode outerHost = new(
            "outer-tabs",
            position == 0
                ? [new NavigationBranch("nested", innerHost), new NavigationBranch("plain", Stack("p"))]
                : [new NavigationBranch("plain", Stack("p")), new NavigationBranch("nested", innerHost)],
            "plain");

        ArgumentException exception = Assert.Throws<ArgumentException>(() => secondary
            ? new SplitNode("mail", Stack("list"), outerHost, SplitColumn.Primary)
            : new SplitNode("mail", outerHost));

        Assert.Equal(secondary ? "secondary" : "primary", exception.ParamName);
    }

    [Fact]
    public void AHostWithoutASplitAtAnyDepthIsAccepted()
    {
        BranchHostNode outerHost = Host("outer-tabs", Host("inner-tabs", Stack("a")));

        SplitNode split = new("mail", outerHost, Stack("detail"));

        Assert.Same(outerHost, split.Primary);
    }

    // No message of the constructors contains an id. Each case breaks one rule with the secret id as every id it has.
    [Fact]
    public void NoMessageContainsAnId()
    {
        StackNode stack = Stack(SecretId);
        SplitNode inner = new(SecretId, stack);
        Func<SplitNode>[] broken =
        [
            () => new SplitNode(SecretId, inner),
            () => new SplitNode(SecretId, stack, inner),
            () => new SplitNode(SecretId, stack, null, SplitColumn.Secondary),
            () => new SplitNode(SecretId, stack, stack, (SplitColumn)9),
            () => new SplitNode(SecretId, null!),
            () => new SplitNode(SecretId, stack, null!),
        ];

        foreach (Func<SplitNode> make in broken)
        {
            ArgumentException exception = Assert.ThrowsAny<ArgumentException>(make);

            Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SplitsWithEqualContentAreEqual()
    {
        SplitNode left = new("mail", Stack("list"), Stack("detail"), SplitColumn.Primary);
        SplitNode right = new("mail", Stack("list"), Stack("detail"), SplitColumn.Primary);

        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.Equal(new SplitNode("mail", Stack("list")), new SplitNode("mail", Stack("list")));
        Assert.Equal(
            new SplitNode("mail", Stack("list")).GetHashCode(),
            new SplitNode("mail", Stack("list")).GetHashCode());
    }

    public static TheoryData<string, SplitNode> DifferentSplits => new()
    {
        { "another id", new SplitNode("other", Stack("list"), Stack("detail")) },
        { "an id that differs in case", new SplitNode("Mail", Stack("list"), Stack("detail")) },
        { "other primary content", new SplitNode("mail", Stack("list", "x"), Stack("detail")) },
        { "other secondary content", new SplitNode("mail", Stack("list"), Stack("detail", "x")) },
        { "no secondary content", new SplitNode("mail", Stack("list")) },
        { "another compact column", new SplitNode("mail", Stack("list"), Stack("detail"), SplitColumn.Primary) },
        { "the columns exchanged", new SplitNode("mail", Stack("detail"), Stack("list")) },
    };

    [Theory]
    [MemberData(nameof(DifferentSplits))]
    public void SplitsThatDifferAreNotEqual(string difference, SplitNode other)
    {
        SplitNode split = new("mail", Stack("list"), Stack("detail"));

        Assert.False(split.Equals(other), difference);
        Assert.False(other.Equals(split), difference);
        Assert.False(split == other, difference);
        Assert.True(split != other, difference);
    }

    // Unequal splits may share a hash code, so this counts the distinct codes of ten splits that differ in one thing
    // rather than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnTheIdBothColumnsAndTheCompactColumn()
    {
        var byId = new HashSet<int>();
        var byPrimary = new HashSet<int>();
        var bySecondary = new HashSet<int>();
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byId.Add(new SplitNode("mail-" + text, Stack("list"), Stack("detail")).GetHashCode());
            byPrimary.Add(new SplitNode("mail", Stack("list", text), Stack("detail")).GetHashCode());
            bySecondary.Add(new SplitNode("mail", Stack("list"), Stack("detail", text)).GetHashCode());
        }

        Assert.True(byId.Count > 1);
        Assert.True(byPrimary.Count > 1);
        Assert.True(bySecondary.Count > 1);

        // The compact column has two values, so ten splits of each, with different ids, show that it counts.
        var matches = 0;
        for (var i = 0; i < 10; i++)
        {
            string id = "mail-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int primary = new SplitNode(id, Stack("list"), Stack("detail"), SplitColumn.Primary).GetHashCode();
            int secondary = new SplitNode(id, Stack("list"), Stack("detail"), SplitColumn.Secondary).GetHashCode();
            if (primary == secondary)
                matches++;
        }

        Assert.True(matches < 10);
    }

    [Fact]
    public void ASplitEqualsItselfAndNotNullOrAnotherType()
    {
        SplitNode split = new("mail", Stack("list"));
        SplitNode same = split;
        SplitNode? none = null;

        Assert.True(split.Equals(same));
        Assert.True(split == same);
        Assert.False(split.Equals((SplitNode?)null));
        Assert.False(split.Equals((object?)null));
        Assert.False(split.Equals("mail"));
        Assert.True(none == null);
        Assert.False(split == none);
        Assert.False(none == split);
        Assert.True(split != none);
    }

    // A split never equals a node of another type, even with the same id, and variables of the base type compare by
    // content.
    [Fact]
    public void NodesHeldAsTheBaseTypeCompareByTypeAndContent()
    {
        NavigationNode split = new SplitNode("main", Stack("list"));
        NavigationNode sameSplit = new SplitNode("main", Stack("list"));
        NavigationNode stack = Stack("main");
        NavigationNode host = Host("main", Stack("list"));

        Assert.NotSame(split, sameSplit);
        Assert.True(split == sameSplit);
        Assert.True(split.Equals(sameSplit));
        Assert.Equal(split.GetHashCode(), sameSplit.GetHashCode());
        Assert.False(split == stack);
        Assert.False(stack == split);
        Assert.False(split == host);
        Assert.False(host.Equals(split));
        Assert.True(split != stack);
    }

    [Fact]
    public void ToStringDoesNotShowTheIdOrTheContent()
    {
        SplitNode split = new(SecretId, Stack(SecretId), Stack(SecretId));

        Assert.Equal("AdamE.AppNav.State.SplitNode", split.ToString());
    }

    private static StackNode Stack(string id, string entryId = "root")
    {
        return new StackNode(id, [new RouteEntry(entryId, new ProductRoute("42"))]);
    }

    private static BranchHostNode Host(string id, NavigationNode content)
    {
        return new BranchHostNode(id, [new NavigationBranch("only", content)], "only");
    }
}
