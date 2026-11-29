using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class NavigationBranchTests
{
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
    public void ABranchKeepsItsIdAndItsContent()
    {
        StackNode content = Stack("home-stack", "a");

        NavigationBranch branch = new("home", content);

        Assert.Equal("home", branch.Id);
        Assert.Same(content, branch.Content);
    }

    [Theory]
    [InlineData(" home")]
    [InlineData("home ")]
    [InlineData("\tHome\n")]
    public void TheIdIsKeptAsGiven(string id)
    {
        NavigationBranch branch = new(id, Stack("s", "a"));

        Assert.Equal(id, branch.Id);
    }

    [Fact]
    public void ANullIdThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new NavigationBranch(null!, Stack("s", "a")));

        Assert.Equal("id", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankIds))]
    public void ABlankIdThrows(string id)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationBranch(id, Stack("s", "a")));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void NullContentThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new NavigationBranch("home", null!));

        Assert.Equal("content", exception.ParamName);
    }

    [Fact]
    public void TheIdIsCheckedBeforeTheContent()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new NavigationBranch(" ", null!));

        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void ABranchCanHoldABranchHost()
    {
        BranchHostNode inner = new("inner", [new NavigationBranch("a", Stack("s", "a"))], "a");

        NavigationBranch branch = new("outer", inner);

        Assert.Same(inner, branch.Content);
    }

    [Fact]
    public void BranchesWithEqualIdsAndEqualContentAreEqual()
    {
        NavigationBranch left = new("home", Stack("s", "a"));
        NavigationBranch right = new("home", Stack("s", "a"));

        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    public static TheoryData<string, NavigationBranch> DifferentBranches => new()
    {
        { "another id", new NavigationBranch("other", Stack("s", "a")) },
        { "an id that differs in case", new NavigationBranch("Home", Stack("s", "a")) },
        { "an id that differs in white space", new NavigationBranch("home ", Stack("s", "a")) },
        { "content with another id", new NavigationBranch("home", Stack("t", "a")) },
        { "content with another entry", new NavigationBranch("home", Stack("s", "b")) },
        {
            "content of another type",
            new NavigationBranch("home", new BranchHostNode("s", [new NavigationBranch("a", Stack("s", "a"))], "a"))
        },
    };

    [Theory]
    [MemberData(nameof(DifferentBranches))]
    public void BranchesThatDifferAreNotEqual(string difference, NavigationBranch other)
    {
        NavigationBranch branch = new("home", Stack("s", "a"));

        Assert.False(branch.Equals(other), difference);
        Assert.False(other.Equals(branch), difference);
        Assert.False(branch == other, difference);
        Assert.True(branch != other, difference);
    }

    // Unequal branches may share a hash code, so this counts the distinct codes of ten branches that differ in one
    // thing rather than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnTheIdAndTheContent()
    {
        var byId = new HashSet<int>();
        var byContent = new HashSet<int>();
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byId.Add(new NavigationBranch("home-" + text, Stack("s", "a")).GetHashCode());
            byContent.Add(new NavigationBranch("home", Stack("s", "a-" + text)).GetHashCode());
        }

        Assert.True(byId.Count > 1);
        Assert.True(byContent.Count > 1);
    }

    [Fact]
    public void ABranchEqualsItselfAndNotNullOrAnotherType()
    {
        NavigationBranch branch = new("home", Stack("s", "a"));
        NavigationBranch same = branch;
        NavigationBranch? none = null;

        Assert.True(branch.Equals(same));
        Assert.True(branch == same);
        Assert.False(branch.Equals((NavigationBranch?)null));
        Assert.False(branch.Equals((object?)null));
        Assert.False(branch.Equals("home"));
        Assert.False(branch.Equals(branch.Content));
        Assert.True(none == null);
        Assert.False(branch == none);
        Assert.False(none == branch);
        Assert.True(branch != none);
    }

    [Fact]
    public void ToStringDoesNotShowTheIdOrTheContent()
    {
        NavigationBranch branch = new("s3cret-id", Stack("s3cret-id", "s3cret-id"));

        Assert.Equal("AdamE.AppNav.State.NavigationBranch", branch.ToString());
    }

    private static StackNode Stack(string id, string entryId)
    {
        return new StackNode(id, [new RouteEntry(entryId, new ProductRoute("42"))]);
    }
}
