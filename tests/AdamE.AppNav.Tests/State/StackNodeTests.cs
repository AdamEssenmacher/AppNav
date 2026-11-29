using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

public sealed class StackNodeTests
{
    // An id that a message must never repeat, since the id of an entry is often built from route values.
    private const string SecretId = "s3cret-id";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");

    // Texts that are empty or only white space: a space, a tab, and a mix of a space, a tab, a line feed, a carriage
    // return, a no-break space and an em space.
    public static TheoryData<string> BlankIds => new()
    {
        "",
        " ",
        "\t",
        " \t\n\r  ",
    };

    [Fact]
    public void AStackKeepsItsIdAndItsEntriesInOrder()
    {
        RouteEntry root = Entry("root");
        RouteEntry middle = Entry("middle");
        RouteEntry top = Entry("top");

        StackNode stack = new("main", [root, middle, top]);

        Assert.Equal("main", stack.Id);
        Assert.Equal(3, stack.Entries.Count);
        Assert.Same(root, stack.Entries[0]);
        Assert.Same(middle, stack.Entries[1]);
        Assert.Same(top, stack.Entries[2]);
        Assert.Same(top, stack.Top);
    }

    [Fact]
    public void TheTopOfAStackOfOneEntryIsThatEntry()
    {
        RouteEntry only = Entry("only");

        StackNode stack = new("main", [only]);

        Assert.Same(only, Assert.Single(stack.Entries));
        Assert.Same(only, stack.Top);
    }

    [Theory]
    [InlineData(" main")]
    [InlineData("main ")]
    [InlineData("\tMain\n")]
    public void TheIdIsKeptAsGiven(string id)
    {
        StackNode stack = new(id, [Entry("a")]);

        Assert.Equal(id, stack.Id);
    }

    [Fact]
    public void ANullIdThrows()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => new StackNode(null!, [Entry("a")]));

        Assert.Equal("id", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankIds))]
    public void ABlankIdThrows(string id)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new StackNode(id, [Entry("a")]));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void NullEntriesThrow()
    {
        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new StackNode("main", null!));

        Assert.Equal("entries", exception.ParamName);
    }

    [Fact]
    public void TheIdIsCheckedBeforeTheEntries()
    {
        ArgumentException blank = Assert.Throws<ArgumentException>(() => new StackNode(" ", null!));
        ArgumentException missing = Assert.Throws<ArgumentNullException>(() => new StackNode(null!, []));

        Assert.Equal("id", blank.ParamName);
        Assert.Equal("id", missing.ParamName);
    }

    [Fact]
    public void AStackWithNoEntriesThrows()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new StackNode("main", []));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("entries", exception.ParamName);
        Assert.Contains("at least one entry", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ANullEntryThrowsAndIsNamedByItsPosition(int position)
    {
        RouteEntry?[] entries = [Entry("a"), Entry("b"), Entry(SecretId)];
        entries[position] = null;

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new StackNode("main", entries!));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Equal("entries", exception.ParamName);
        Assert.Contains($"position {position} ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    // The two entries need not be equal, only to have the same id. Positions count from zero.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 3)]
    [InlineData(2, 3)]
    public void TwoEntriesWithTheSameIdThrowAndAreNamedByTheirPositions(int earlier, int later)
    {
        RouteEntry[] entries = [Entry("a"), Entry("b"), Entry("c"), Entry("d")];
        entries[earlier] = new RouteEntry(SecretId, new ProductRoute("1"));
        entries[later] = new RouteEntry(SecretId, new ProductRoute("2"));

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new StackNode("main", entries));

        Assert.Equal("entries", exception.ParamName);
        Assert.Contains($"positions {earlier} and {later} ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameEntryTwiceThrows()
    {
        RouteEntry entry = Entry("a");

        ArgumentException exception = Assert.Throws<ArgumentException>(() => new StackNode("main", [entry, entry]));

        Assert.Equal("entries", exception.ParamName);
    }

    // Ids are compared ordinally and case-sensitively, and nothing is trimmed, so these are all different ids.
    [Fact]
    public void EntryIdsThatDifferInCaseOrWhiteSpaceAreDistinct()
    {
        StackNode stack = new("main", [Entry("a"), Entry("A"), Entry(" a"), Entry("a ")]);

        Assert.Equal(4, stack.Entries.Count);
    }

    [Fact]
    public void TheSameRouteCanBeInAStackTwiceUnderTwoIds()
    {
        ProductRoute route = new("42");

        StackNode stack = new("main", [new RouteEntry("first", route), new RouteEntry("second", route)]);

        Assert.Equal(2, stack.Entries.Count);
    }

    [Fact]
    public void TheEntriesAreCopiedSoALaterChangeToTheirSourceDoesNotChangeTheStack()
    {
        RouteEntry first = Entry("first");
        List<RouteEntry> source = [first, Entry("second")];

        StackNode stack = new("main", source);
        source.Clear();
        source.Add(Entry("other"));

        Assert.Equal(2, stack.Entries.Count);
        Assert.Same(first, stack.Entries[0]);
        Assert.Equal("second", stack.Top.Id);
    }

    [Fact]
    public void TheEntriesAreEnumeratedOnce()
    {
        var enumerations = 0;
        IEnumerable<RouteEntry> Entries()
        {
            enumerations++;
            yield return Entry("a");
            yield return Entry("b");
        }

        StackNode stack = new("main", Entries());

        Assert.Equal(1, enumerations);
        Assert.Equal(2, stack.Entries.Count);
    }

    [Fact]
    public void TheEntriesCannotBeChangedThroughTheList()
    {
        RouteEntry[] source = [Entry("a"), Entry("b")];
        StackNode stack = new("main", source);

        Assert.IsNotType<RouteEntry[]>(stack.Entries);
        IList<RouteEntry> list = Assert.IsAssignableFrom<IList<RouteEntry>>(stack.Entries);
        Assert.True(list.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => list[0] = Entry("c"));
        Assert.Throws<NotSupportedException>(() => list.Add(Entry("c")));
        Assert.Same(stack.Entries, stack.Entries);
    }

    [Fact]
    public void StacksWithEqualIdsAndEqualEntriesInTheSameOrderAreEqual()
    {
        StackNode left = new("main", [Entry("a"), Entry("b", "spring")]);
        StackNode right = new("main", [Entry("a"), Entry("b", "spring")]);

        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Fact]
    public void AStackEqualsItself()
    {
        StackNode stack = new("main", [Entry("a")]);
        StackNode same = stack;

        Assert.True(stack.Equals(same));
        Assert.True(stack == same);
    }

    public static TheoryData<string, StackNode> DifferentStacks => new()
    {
        { "another id", new StackNode("other", [Entry("a"), Entry("b")]) },
        { "an id that differs in case", new StackNode("Main", [Entry("a"), Entry("b")]) },
        { "an id that differs in white space", new StackNode("main ", [Entry("a"), Entry("b")]) },
        { "the entries in another order", new StackNode("main", [Entry("b"), Entry("a")]) },
        { "one entry fewer", new StackNode("main", [Entry("a")]) },
        { "one entry more", new StackNode("main", [Entry("a"), Entry("b"), Entry("c")]) },
        { "an entry with another id", new StackNode("main", [Entry("a"), Entry("c")]) },
        {
            "an entry with another route",
            new StackNode("main", [Entry("a"), new RouteEntry("b", new ProductRoute("x"))])
        },
        { "an entry with other metadata", new StackNode("main", [Entry("a"), Entry("b", "spring")]) },
    };

    [Theory]
    [MemberData(nameof(DifferentStacks))]
    public void StacksThatDifferAreNotEqual(string difference, StackNode other)
    {
        StackNode stack = new("main", [Entry("a"), Entry("b")]);

        Assert.False(stack.Equals(other), difference);
        Assert.False(other.Equals(stack), difference);
        Assert.False(stack == other, difference);
        Assert.True(stack != other, difference);
        Assert.NotEqual(stack.GetHashCode(), other.GetHashCode());
    }

    [Fact]
    public void AStackDoesNotEqualNullOrAnotherType()
    {
        StackNode stack = new("main", [Entry("a")]);

        Assert.False(stack.Equals((StackNode?)null));
        Assert.False(stack.Equals((object?)null));
        Assert.False(stack.Equals((NavigationNode?)null));
        Assert.False(stack.Equals("main"));
        Assert.False(stack.Equals(stack.Top));
    }

    [Fact]
    public void TheOperatorsHandleNullOnEitherSide()
    {
        StackNode stack = new("main", [Entry("a")]);
        StackNode? none = null;

        Assert.True(none == null);
        Assert.False(none != null);
        Assert.False(stack == none);
        Assert.False(none == stack);
        Assert.True(stack != none);
        Assert.True(none != stack);
    }

    // Variables of the base type compare by content too, not by reference, so that code that holds a node without
    // knowing its type gets the same answer.
    [Fact]
    public void NodesHeldAsTheBaseTypeCompareByContent()
    {
        NavigationNode left = new StackNode("main", [Entry("a")]);
        NavigationNode right = new StackNode("main", [Entry("a")]);
        NavigationNode other = new StackNode("main", [Entry("b")]);
        NavigationNode? none = null;

        Assert.NotSame(left, right);
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.True(left.Equals(right));
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.False(left == other);
        Assert.True(left != other);
        Assert.False(left.Equals(other));
        Assert.False(left == none);
        Assert.False(none == left);
        Assert.True(none == null);
        Assert.True(left != none);
    }

    [Fact]
    public void ToStringDoesNotShowTheIdOrTheEntries()
    {
        StackNode stack = new(SecretId, [new RouteEntry(SecretId, new ProductRoute(SecretId))]);

        Assert.Equal("AdamE.AppNav.State.StackNode", stack.ToString());
    }

    private static RouteEntry Entry(string id, string? campaign = null)
    {
        ProductRoute route = new("42");
        return campaign is null
            ? new RouteEntry(id, route)
            : new RouteEntry(id, route, RouteMetadata.Empty.With(Campaign, campaign));
    }
}
