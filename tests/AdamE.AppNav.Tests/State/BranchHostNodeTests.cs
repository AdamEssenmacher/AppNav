using System.Collections;
using System.Collections.Immutable;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class BranchHostNodeTests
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
    public void AHostKeepsItsIdItsBranchesInOrderAndItsSelectedBranch()
    {
        NavigationBranch home = Branch("home");
        NavigationBranch search = Branch("search");
        NavigationBranch settings = Branch("settings");

        BranchHostNode host = new("tabs", [home, search, settings], "search");

        Assert.Equal("tabs", host.Id);
        Assert.Equal(3, host.Branches.Count);
        Assert.Same(home, host.Branches[0]);
        Assert.Same(search, host.Branches[1]);
        Assert.Same(settings, host.Branches[2]);
        Assert.Equal("search", host.SelectedBranchId);
        Assert.Same(search, host.SelectedBranch);
        Assert.Null(host.DefaultBranchId);
    }

    [Theory]
    [InlineData("home")]
    [InlineData("search")]
    public void AHostKeepsItsDefaultBranch(string defaultBranchId)
    {
        BranchHostNode host = new("tabs", [Branch("home"), Branch("search")], "search", defaultBranchId);

        Assert.Equal(defaultBranchId, host.DefaultBranchId);
        Assert.Equal("search", host.SelectedBranchId);
    }

    [Fact]
    public void ANullDefaultBranchIdGivesAHostWithNoDefaultBranch()
    {
        BranchHostNode host = new("tabs", [Branch("home")], "home", null);

        Assert.Null(host.DefaultBranchId);
        Assert.Equal(new BranchHostNode("tabs", [Branch("home")], "home"), host);
    }

    [Fact]
    public void AHostOfOneBranchSelectsIt()
    {
        NavigationBranch only = Branch("only");

        BranchHostNode host = new("tabs", [only], "only");

        Assert.Same(only, Assert.Single(host.Branches));
        Assert.Same(only, host.SelectedBranch);
    }

    [Theory]
    [InlineData(" tabs")]
    [InlineData("tabs ")]
    [InlineData("\tTabs\n")]
    public void TheIdIsKeptAsGiven(string id)
    {
        BranchHostNode host = new(id, [Branch("home")], "home");

        Assert.Equal(id, host.Id);
    }

    [Fact]
    public void ANullIdThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new BranchHostNode(null!, [Branch("home")], "home"));

        Assert.Equal("id", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankIds))]
    public void ABlankIdThrows(string id)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new BranchHostNode(id, [Branch("home")], "home"));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void NullBranchesThrow()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new BranchHostNode("tabs", null!, "home"));

        Assert.Equal("branches", exception.ParamName);
    }

    [Fact]
    public void AHostWithNoBranchesThrows()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new BranchHostNode("tabs", [], "home"));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("branches", exception.ParamName);
        Assert.Contains("at least one branch", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ANullBranchThrowsAndIsNamedByItsPosition(int position)
    {
        NavigationBranch?[] branches = [Branch("a"), Branch("b"), Branch(SecretId)];
        branches[position] = null;

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new BranchHostNode("tabs", branches!, "a"));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("branches", exception.ParamName);
        Assert.Contains($"position {position} ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // The two branches need not be equal, only to have the same id. Positions count from zero.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 3)]
    [InlineData(2, 3)]
    public void TwoBranchesWithTheSameIdThrowAndAreNamedByTheirPositions(int earlier, int later)
    {
        NavigationBranch[] branches = [Branch("a"), Branch("b"), Branch("c"), Branch("d")];
        branches[earlier] = Branch(SecretId, "x");
        branches[later] = Branch(SecretId, "y");

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new BranchHostNode("tabs", branches, SecretId));

        Assert.Equal("branches", exception.ParamName);
        Assert.Contains($"positions {earlier} and {later} ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // Ids are compared ordinally and case-sensitively, and nothing is trimmed, so these are all different ids.
    [Fact]
    public void BranchIdsThatDifferInCaseOrWhiteSpaceAreDistinct()
    {
        BranchHostNode host = new("tabs", [Branch("a"), Branch("A"), Branch(" a"), Branch("a ")], "A");

        Assert.Equal(4, host.Branches.Count);
        Assert.Same(host.Branches[1], host.SelectedBranch);
    }

    [Fact]
    public void ANullSelectedBranchIdThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new BranchHostNode("tabs", [Branch("home")], null!));

        Assert.Equal("selectedBranchId", exception.ParamName);
    }

    [Theory]
    [InlineData("search")]
    [InlineData("Home")]
    [InlineData("home ")]
    [InlineData("")]
    [InlineData(" ")]
    public void ASelectedBranchIdThatNamesNoBranchThrows(string selectedBranchId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new BranchHostNode("tabs", [Branch("home"), Branch(SecretId)], selectedBranchId));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("selectedBranchId", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("search")]
    [InlineData("Home")]
    [InlineData("home ")]
    [InlineData("")]
    [InlineData(" ")]
    public void ADefaultBranchIdThatNamesNoBranchThrows(string defaultBranchId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new BranchHostNode("tabs", [Branch("home"), Branch(SecretId)], "home", defaultBranchId));

        Assert.Equal("defaultBranchId", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // No message of the constructor contains an id: not the host's, not a branch's, and not the selected or default
    // id that names no branch. Each case breaks one rule with the secret id as every id it has.
    [Fact]
    public void NoMessageContainsAnId()
    {
        NavigationBranch secret = Branch(SecretId);
        Func<BranchHostNode>[] broken =
        [
            () => new BranchHostNode(SecretId, [], SecretId, SecretId),
            () => new BranchHostNode(SecretId, [secret, null!], SecretId, SecretId),
            () => new BranchHostNode(SecretId, [secret, Branch(SecretId, "other")], SecretId, SecretId),
            () => new BranchHostNode(SecretId, [Branch("home")], SecretId, "home"),
            () => new BranchHostNode(SecretId, [Branch("home")], SecretId),
            () => new BranchHostNode(SecretId, [Branch("home")], "home", SecretId),
            () => new BranchHostNode(SecretId, [secret], null!, SecretId),
            () => new BranchHostNode(SecretId, null!, SecretId, SecretId),
        ];

        foreach (Func<BranchHostNode> make in broken)
        {
            ArgumentException exception = Assert.ThrowsAny<ArgumentException>(make);

            Assert.DoesNotContain(SecretId, exception.ToString(), StringComparison.Ordinal);
        }
    }

    // The arguments are checked in order: the id, the branches, the selected branch, the default branch.
    [Fact]
    public void TheArgumentsAreCheckedInOrder()
    {
        Assert.Equal(
            "id",
            Assert.Throws<ArgumentException>(() => new BranchHostNode(" ", null!, null!, "none")).ParamName);
        Assert.Equal(
            "branches",
            Assert.Throws<ArgumentNullException>(() => new BranchHostNode("tabs", null!, null!, "none")).ParamName);
        Assert.Equal(
            "branches",
            Assert.Throws<ArgumentException>(() => new BranchHostNode("tabs", [], null!, "none")).ParamName);
        Assert.Equal(
            "selectedBranchId",
            Assert.Throws<ArgumentException>(
                () => new BranchHostNode("tabs", [Branch("home")], "none", "none")).ParamName);
        Assert.Equal(
            "selectedBranchId",
            Assert.Throws<ArgumentNullException>(
                () => new BranchHostNode("tabs", [Branch("home")], null!, "none")).ParamName);
        Assert.Equal(
            "defaultBranchId",
            Assert.Throws<ArgumentException>(
                () => new BranchHostNode("tabs", [Branch("home")], "home", "none")).ParamName);
    }

    [Fact]
    public void TheBranchesAreCopiedSoALaterChangeToTheirSourceDoesNotChangeTheHost()
    {
        NavigationBranch home = Branch("home");
        List<NavigationBranch> source = [home, Branch("search")];

        BranchHostNode host = new("tabs", source, "home");
        source.Clear();
        source.Add(Branch("other"));

        Assert.Equal(2, host.Branches.Count);
        Assert.Same(home, host.Branches[0]);
        Assert.Same(home, host.SelectedBranch);
    }

    // A collection that keeps whatever array it is asked to copy itself into, as a hostile or careless one could. The
    // host never hands it one, so it has nothing of the host's to change.
    [Fact]
    public void ACollectionThatKeepsTheArrayItCopiesToCannotChangeTheHost()
    {
        NavigationBranch home = Branch("home");
        NavigationBranch search = Branch("search");
        var source = new KeepingCollection([home, search]);

        BranchHostNode host = new("tabs", source, "search");
        foreach (NavigationBranch?[] kept in source.Kept)
            Array.Clear(kept);

        Assert.Same(home, host.Branches[0]);
        Assert.Same(search, host.Branches[1]);
        Assert.Same(search, host.SelectedBranch);
    }

    // A default ImmutableArray is not null and not empty: enumerating it throws, and that exception is not replaced.
    [Fact]
    public void ADefaultImmutableArrayThrowsItsOwnException()
    {
        ImmutableArray<NavigationBranch> branches = default;

        Assert.Throws<InvalidOperationException>(() => new BranchHostNode("tabs", branches, "home"));
        Assert.Throws<ArgumentException>(
            () => new BranchHostNode("tabs", ImmutableArray<NavigationBranch>.Empty, "home"));
    }

    [Fact]
    public void TheBranchesAreEnumeratedOnce()
    {
        var enumerations = 0;
        IEnumerable<NavigationBranch> Branches()
        {
            enumerations++;
            yield return Branch("home");
            yield return Branch("search");
        }

        BranchHostNode host = new("tabs", Branches(), "search", "home");

        Assert.Equal(1, enumerations);
        Assert.Equal(2, host.Branches.Count);
    }

    [Fact]
    public void TheBranchesCannotBeChangedThroughTheList()
    {
        NavigationBranch[] source = [Branch("home"), Branch("search")];
        BranchHostNode host = new("tabs", source, "home");

        Assert.IsNotType<NavigationBranch[]>(host.Branches);
        IList<NavigationBranch> list = Assert.IsAssignableFrom<IList<NavigationBranch>>(host.Branches);
        Assert.True(list.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => list[0] = Branch("other"));
        Assert.Throws<NotSupportedException>(() => list.Add(Branch("other")));
        Assert.Same(host.Branches, host.Branches);
    }

    [Fact]
    public void ABranchCanHoldAnotherHost()
    {
        BranchHostNode inner = new("inner", [Branch("a"), Branch("b")], "b");

        BranchHostNode outer = new("outer", [new NavigationBranch("first", inner), Branch("second")], "first");

        Assert.Same(inner, outer.SelectedBranch.Content);
    }

    [Fact]
    public void HostsWithEqualContentAreEqual()
    {
        BranchHostNode left = new("tabs", [Branch("home"), Branch("search")], "search", "home");
        BranchHostNode right = new("tabs", [Branch("home"), Branch("search")], "search", "home");

        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    public static TheoryData<string, BranchHostNode> DifferentHosts => new()
    {
        { "another id", Host("other", "search", "home", Branch("home"), Branch("search")) },
        { "an id that differs in case", Host("Tabs", "search", "home", Branch("home"), Branch("search")) },
        { "another selected branch", Host("tabs", "home", "home", Branch("home"), Branch("search")) },
        { "another default branch", Host("tabs", "search", "search", Branch("home"), Branch("search")) },
        { "no default branch", Host("tabs", "search", null, Branch("home"), Branch("search")) },
        { "the branches in another order", Host("tabs", "search", "home", Branch("search"), Branch("home")) },
        { "one branch more", Host("tabs", "search", "home", Branch("home"), Branch("search"), Branch("x")) },
        { "a branch with other content", Host("tabs", "search", "home", Branch("home"), Branch("search", "x")) },
    };

    [Theory]
    [MemberData(nameof(DifferentHosts))]
    public void HostsThatDifferAreNotEqual(string difference, BranchHostNode other)
    {
        BranchHostNode host = new("tabs", [Branch("home"), Branch("search")], "search", "home");

        Assert.False(host.Equals(other), difference);
        Assert.False(other.Equals(host), difference);
        Assert.False(host == other, difference);
        Assert.True(host != other, difference);
    }

    // Unequal hosts may share a hash code, so this counts the distinct codes of ten hosts that differ in one thing
    // rather than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnTheIdEveryBranchAndTheSelectedAndDefaultBranches()
    {
        var byId = new HashSet<int>();
        var byFirstBranch = new HashSet<int>();
        var byMiddleBranch = new HashSet<int>();
        var byLastBranch = new HashSet<int>();
        var bySelected = new HashSet<int>();
        var byDefault = new HashSet<int>();
        NavigationBranch[] ten = [.. Enumerable.Range(0, 10).Select(i => Branch("b" + i))];
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byId.Add(Host("tabs-" + text, "home", null, Branch("home")).GetHashCode());
            byFirstBranch.Add(
                Host("tabs", "b", null, Branch("a", "entry-" + text), Branch("b"), Branch("c")).GetHashCode());
            byMiddleBranch.Add(
                Host("tabs", "a", null, Branch("a"), Branch("b", "entry-" + text), Branch("c")).GetHashCode());
            byLastBranch.Add(
                Host("tabs", "a", null, Branch("a"), Branch("b"), Branch("c", "entry-" + text)).GetHashCode());
            bySelected.Add(Host("tabs", "b" + text, null, ten).GetHashCode());
            byDefault.Add(Host("tabs", "b0", "b" + text, ten).GetHashCode());
        }

        Assert.True(byId.Count > 1);
        Assert.True(byFirstBranch.Count > 1);
        Assert.True(byMiddleBranch.Count > 1);
        Assert.True(byLastBranch.Count > 1);
        Assert.True(bySelected.Count > 1);
        Assert.True(byDefault.Count > 1);
    }

    [Fact]
    public void AHostEqualsItselfAndNotNullOrAnotherType()
    {
        BranchHostNode host = new("tabs", [Branch("home")], "home");
        BranchHostNode same = host;
        BranchHostNode? none = null;

        Assert.True(host.Equals(same));
        Assert.True(host == same);
        Assert.False(host.Equals((BranchHostNode?)null));
        Assert.False(host.Equals((object?)null));
        Assert.False(host.Equals("tabs"));
        Assert.True(none == null);
        Assert.False(host == none);
        Assert.False(none == host);
        Assert.True(host != none);
    }

    // A host and a stack are different types of node, so they are never equal, even with the same id, and variables
    // of the base type compare by content.
    [Fact]
    public void NodesHeldAsTheBaseTypeCompareByTypeAndContent()
    {
        NavigationNode host = new BranchHostNode("main", [Branch("home")], "home");
        NavigationNode sameHost = new BranchHostNode("main", [Branch("home")], "home");
        NavigationNode stack = new StackNode("main", [new RouteEntry("a", new ProductRoute("42"))]);

        Assert.NotSame(host, sameHost);
        Assert.True(host == sameHost);
        Assert.True(host.Equals(sameHost));
        Assert.Equal(host.GetHashCode(), sameHost.GetHashCode());
        Assert.False(host == stack);
        Assert.False(stack == host);
        Assert.True(host != stack);
        Assert.False(host.Equals(stack));
        Assert.False(stack.Equals(host));
    }

    [Fact]
    public void ToStringDoesNotShowTheIdOrTheBranches()
    {
        BranchHostNode host = new(SecretId, [Branch(SecretId)], SecretId, SecretId);

        Assert.Equal("AdamE.AppNav.State.BranchHostNode", host.ToString());
    }

    // Hands out its items like any collection, and keeps every array that CopyTo is given.
    private sealed class KeepingCollection(NavigationBranch[] items) : ICollection<NavigationBranch>
    {
        public List<NavigationBranch?[]> Kept { get; } = [];

        public int Count => items.Length;

        public bool IsReadOnly => true;

        public void CopyTo(NavigationBranch[] array, int arrayIndex)
        {
            Kept.Add(array);
            items.CopyTo(array, arrayIndex);
        }

        public IEnumerator<NavigationBranch> GetEnumerator()
        {
            return ((IEnumerable<NavigationBranch>)items).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public bool Contains(NavigationBranch item)
        {
            return Array.IndexOf(items, item) >= 0;
        }

        public void Add(NavigationBranch item)
        {
            throw new NotSupportedException();
        }

        public void Clear()
        {
            throw new NotSupportedException();
        }

        public bool Remove(NavigationBranch item)
        {
            throw new NotSupportedException();
        }
    }

    private static NavigationBranch Branch(string id, string entryId = "root")
    {
        StackNode stack = new(id + "-stack", [new RouteEntry(entryId, new ProductRoute("42"))]);
        return new NavigationBranch(id, stack);
    }

    private static BranchHostNode Host(
        string id,
        string selectedBranchId,
        string? defaultBranchId,
        params NavigationBranch[] branches)
    {
        return new BranchHostNode(id, branches, selectedBranchId, defaultBranchId);
    }
}
