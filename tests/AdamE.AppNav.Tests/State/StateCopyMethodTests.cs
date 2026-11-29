using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.State;

// The methods that make a changed copy of a part of the navigation state. Each returns a new value made through the
// type's constructor, so every rule of the type holds for the copy, and leaves the original as it was.
public sealed class StateCopyMethodTests
{
    // An id that a message must never repeat.
    private const string SecretId = "s3cret-id";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");

    [Fact]
    public void AnEntryWithAnotherRouteKeepsItsIdAndMetadata()
    {
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        RouteEntry entry = new("item", new ProductRoute("1"), metadata);
        ProductRoute other = new("2");

        RouteEntry copy = entry.WithRoute(other);

        Assert.Equal("item", copy.Id);
        Assert.Same(other, copy.Route);
        Assert.Same(metadata, copy.Metadata);
        Assert.Equal(new ProductRoute("1"), entry.Route);
        Assert.Equal("route", Assert.Throws<ArgumentNullException>(() => entry.WithRoute(null!)).ParamName);
    }

    [Fact]
    public void AnEntryWithOtherMetadataKeepsItsIdAndRoute()
    {
        ProductRoute route = new("1");
        RouteEntry entry = new("item", route, RouteMetadata.Empty.With(Campaign, "spring"));
        RouteMetadata other = RouteMetadata.Empty.With(Campaign, "autumn");

        RouteEntry copy = entry.WithMetadata(other);

        Assert.Equal("item", copy.Id);
        Assert.Same(route, copy.Route);
        Assert.Same(other, copy.Metadata);
        Assert.True(entry.Metadata.TryGet(Campaign, out string? kept));
        Assert.Equal("spring", kept);
        Assert.Equal(0, entry.WithMetadata(RouteMetadata.Empty).Metadata.Count);
        Assert.Equal("metadata", Assert.Throws<ArgumentNullException>(() => entry.WithMetadata(null!)).ParamName);
    }

    [Fact]
    public void AStackWithOtherEntriesKeepsItsId()
    {
        StackNode stack = Stack("main", "a", "b", "c");

        StackNode copy = stack.WithEntries([stack.Entries[0]]);

        Assert.Equal("main", copy.Id);
        Assert.Same(stack.Entries[0], Assert.Single(copy.Entries));
        Assert.Equal(3, stack.Entries.Count);
    }

    // The copy is made by the constructor, so its rules hold: at least one entry, none null, distinct ids.
    [Fact]
    public void AStackWithOtherEntriesIsCheckedAsANewStackIs()
    {
        StackNode stack = Stack("main", "a");

        Assert.Equal("entries", Assert.Throws<ArgumentNullException>(() => stack.WithEntries(null!)).ParamName);
        Assert.Equal("entries", Assert.Throws<ArgumentException>(() => stack.WithEntries([])).ParamName);
        Assert.Equal(
            "entries",
            Assert.Throws<ArgumentException>(() => stack.WithEntries([Entry("x"), null!])).ParamName);
        Assert.Equal(
            "entries",
            Assert.Throws<ArgumentException>(() => stack.WithEntries([Entry("x"), Entry("x")])).ParamName);
    }

    [Fact]
    public void PushPutsAnEntryOnTop()
    {
        StackNode stack = Stack("main", "a", "b");
        RouteEntry pushed = Entry("c");

        StackNode copy = stack.Push(pushed);

        Assert.Equal("main", copy.Id);
        Assert.Equal(3, copy.Entries.Count);
        Assert.Same(stack.Entries[0], copy.Entries[0]);
        Assert.Same(stack.Entries[1], copy.Entries[1]);
        Assert.Same(pushed, copy.Top);
        Assert.Equal(2, stack.Entries.Count);
        Assert.Equal("b", stack.Top.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void PushRefusesAnEntryWithAnIdAlreadyInTheStack(int position)
    {
        string[] ids = ["a", "b"];
        ids[position] = SecretId;
        StackNode stack = Stack("main", ids);

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => stack.Push(new RouteEntry(SecretId, new ProductRoute("other"))));

        Assert.Equal("entry", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        Assert.Equal("entry", Assert.Throws<ArgumentNullException>(() => stack.Push(null!)).ParamName);
    }

    // Ids are compared case-sensitively, so one that differs only in case is another id.
    [Fact]
    public void PushAcceptsAnEntryWhoseIdDiffersOnlyInCase()
    {
        StackNode copy = Stack("main", "a").Push(Entry("A"));

        Assert.Equal(Stack("main", "a", "A"), copy);
    }

    [Fact]
    public void PopRemovesTheTop()
    {
        StackNode stack = Stack("main", "a", "b", "c");

        StackNode copy = stack.Pop();

        Assert.Equal("main", copy.Id);
        Assert.Equal(2, copy.Entries.Count);
        Assert.Same(stack.Entries[1], copy.Top);
        Assert.Equal(3, stack.Entries.Count);
        Assert.Equal(Stack("main", "a"), copy.Pop());
        Assert.Equal(stack, copy.Push(stack.Top));
    }

    // A stack always has an entry, so the last one cannot be popped.
    [Fact]
    public void PopRefusesAStackOfOneEntry()
    {
        StackNode stack = Stack(SecretId, SecretId);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => stack.Pop());

        Assert.Contains("at least one entry", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ABranchWithOtherContentKeepsItsId()
    {
        NavigationBranch branch = new("home", Stack("s", "a"));
        StackNode other = Stack("s", "a", "b");

        NavigationBranch copy = branch.WithContent(other);

        Assert.Equal("home", copy.Id);
        Assert.Same(other, copy.Content);
        Assert.Equal(Stack("s", "a"), branch.Content);
        Assert.Equal("content", Assert.Throws<ArgumentNullException>(() => branch.WithContent(null!)).ParamName);
    }

    [Fact]
    public void AHostWithAnotherBranchSelectedKeepsEverythingElse()
    {
        BranchHostNode host = Host("home", "home", "home", "search", "settings");

        BranchHostNode copy = host.WithSelectedBranch("settings");

        Assert.Equal("tabs", copy.Id);
        Assert.Equal("settings", copy.SelectedBranchId);
        Assert.Same(host.Branches[2], copy.SelectedBranch);
        Assert.Equal("home", copy.DefaultBranchId);
        Assert.Equal(host.Branches, copy.Branches);
        Assert.Equal("home", host.SelectedBranchId);
    }

    [Fact]
    public void SelectingABranchThatTheHostDoesNotHaveThrows()
    {
        BranchHostNode host = Host("home", null, "home", SecretId);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => host.WithSelectedBranch("Home"));

        Assert.Equal("selectedBranchId", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        Assert.Equal(
            "selectedBranchId",
            Assert.Throws<ArgumentNullException>(() => host.WithSelectedBranch(null!)).ParamName);
    }

    [Theory]
    [InlineData("home", 0)]
    [InlineData("search", 1)]
    [InlineData("settings", 2)]
    public void AHostWithABranchReplacedKeepsItsPlaceAndEverythingElse(string id, int position)
    {
        BranchHostNode host = Host("search", "home", "home", "search", "settings");
        NavigationBranch replacement = new(id, Stack(id + "-stack", "root", "pushed"));

        BranchHostNode copy = host.WithBranch(replacement);

        Assert.Equal(3, copy.Branches.Count);
        for (var i = 0; i < 3; i++)
            Assert.Same(i == position ? replacement : host.Branches[i], copy.Branches[i]);

        Assert.Equal("search", copy.SelectedBranchId);
        Assert.Equal("home", copy.DefaultBranchId);
        Assert.NotSame(replacement, host.Branches[position]);
    }

    [Fact]
    public void ReplacingABranchThatTheHostDoesNotHaveThrows()
    {
        BranchHostNode host = Host("home", null, "home");

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => host.WithBranch(new NavigationBranch(SecretId, Stack("s", "a"))));

        Assert.Equal("branch", exception.ParamName);
        Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        Assert.Equal("branch", Assert.Throws<ArgumentNullException>(() => host.WithBranch(null!)).ParamName);
    }

    [Fact]
    public void AHostWithOtherBranchesKeepsItsIdAndItsSelectedAndDefaultBranchIds()
    {
        BranchHostNode host = Host("search", "home", "home", "search");
        NavigationBranch[] branches = [Branch("extra"), Branch("search"), Branch("home")];

        BranchHostNode copy = host.WithBranches(branches);

        Assert.Equal("tabs", copy.Id);
        Assert.Equal(branches, copy.Branches);
        Assert.Equal("search", copy.SelectedBranchId);
        Assert.Same(branches[1], copy.SelectedBranch);
        Assert.Equal("home", copy.DefaultBranchId);
        Assert.Equal(2, host.Branches.Count);
    }

    // The new branches must still have the branches the host keeps selected and as its default, and every failure
    // names the one parameter the method has.
    [Fact]
    public void AHostWithOtherBranchesIsCheckedAsANewHostIs()
    {
        BranchHostNode host = Host(SecretId, "home", "home", SecretId);

        Assert.Equal("branches", Assert.Throws<ArgumentNullException>(() => host.WithBranches(null!)).ParamName);
        ArgumentException[] refused =
        [
            Assert.Throws<ArgumentException>(() => host.WithBranches([])),
            Assert.Throws<ArgumentException>(() => host.WithBranches([Branch("home"), null!])),
            Assert.Throws<ArgumentException>(() => host.WithBranches([Branch("home"), Branch("other")])),
            Assert.Throws<ArgumentException>(() => host.WithBranches([Branch(SecretId), Branch("other")])),
            Assert.Throws<ArgumentException>(
                () => host.WithBranches([Branch("home"), Branch(SecretId), Branch(SecretId)])),
        ];

        foreach (ArgumentException exception in refused)
        {
            Assert.Equal("branches", exception.ParamName);
            Assert.DoesNotContain(SecretId, exception.Message, StringComparison.Ordinal);
        }

        Assert.Contains("selected", refused[2].Message, StringComparison.Ordinal);
        Assert.Contains("default", refused[3].Message, StringComparison.Ordinal);
    }

    // Ids are compared case-sensitively, so a branch whose id differs only in case is another branch.
    [Fact]
    public void ABranchWhoseIdDiffersOnlyInCaseIsAnotherBranch()
    {
        BranchHostNode host = Host("home", "search", "home", "search");
        BranchHostNode both = Host("home", null, "HOME", "home");
        NavigationBranch replacement = new("home", Stack("other", "a"));

        Assert.Equal("branch", Assert.Throws<ArgumentException>(() => host.WithBranch(Branch("Home"))).ParamName);
        Assert.Same(both.Branches[0], both.WithBranch(replacement).Branches[0]);
        Assert.Same(replacement, both.WithBranch(replacement).Branches[1]);

        ArgumentException selected = Assert.Throws<ArgumentException>(
            () => host.WithBranches([Branch("Home"), Branch("search")]));
        ArgumentException @default = Assert.Throws<ArgumentException>(
            () => host.WithBranches([Branch("home"), Branch("Search")]));

        Assert.Equal("branches", selected.ParamName);
        Assert.Equal("branches", @default.ParamName);
    }

    [Fact]
    public void TheCopiesOfAHostWithNoDefaultBranchHaveNone()
    {
        BranchHostNode host = Host("home", null, "home", "search");

        Assert.Equal(Host("search", null, "home", "search"), host.WithSelectedBranch("search"));
        Assert.Equal(host, host.WithBranch(Branch("search")));
        Assert.Equal(Host("home", null, "other", "home"), host.WithBranches([Branch("other"), Branch("home")]));
    }

    [Fact]
    public void TheBranchesGivenAreEnumeratedOnce()
    {
        BranchHostNode host = Host("home", "home", "home");
        var enumerations = 0;
        IEnumerable<NavigationBranch> Branches()
        {
            enumerations++;
            yield return Branch("home");
            yield return Branch("other");
        }

        BranchHostNode copy = host.WithBranches(Branches());

        Assert.Equal(1, enumerations);
        Assert.Equal(2, copy.Branches.Count);
    }

    [Fact]
    public void ASplitWithOtherPrimaryContentKeepsEverythingElse()
    {
        SplitNode split = new("mail", Stack("list", "a"), Stack("detail", "b"), SplitColumn.Primary);
        StackNode other = Stack("list", "a", "c");

        SplitNode copy = split.WithPrimary(other);

        Assert.Equal("mail", copy.Id);
        Assert.Same(other, copy.Primary);
        Assert.Same(split.Secondary, copy.Secondary);
        Assert.Equal(SplitColumn.Primary, copy.CompactColumn);
        Assert.Equal(Stack("list", "a"), split.Primary);
        Assert.Equal("primary", Assert.Throws<ArgumentNullException>(() => split.WithPrimary(null!)).ParamName);
        Assert.Equal("primary", Assert.Throws<ArgumentException>(() => split.WithPrimary(split)).ParamName);
    }

    // Selecting something shows it: the secondary column becomes the compact column, whatever it was.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASplitWithSecondaryContentHasTheSecondaryColumnAsItsCompactColumn(bool hadSecondary)
    {
        SplitNode split = hadSecondary
            ? new SplitNode("mail", Stack("list", "a"), Stack("detail", "b"), SplitColumn.Primary)
            : new SplitNode("mail", Stack("list", "a"));
        StackNode selected = Stack("detail", "c");

        SplitNode copy = split.WithSecondary(selected);

        Assert.Equal("mail", copy.Id);
        Assert.Same(split.Primary, copy.Primary);
        Assert.Same(selected, copy.Secondary);
        Assert.Equal(SplitColumn.Secondary, copy.CompactColumn);
        Assert.Equal(SplitColumn.Primary, split.CompactColumn);
    }

    [Theory]
    [InlineData(SplitColumn.Primary)]
    [InlineData(SplitColumn.Secondary)]
    public void ASplitWithSecondaryContentAndACompactColumnKeepsBoth(SplitColumn compactColumn)
    {
        SplitNode split = new("mail", Stack("list", "a"));
        StackNode selected = Stack("detail", "c");

        SplitNode copy = split.WithSecondary(selected, compactColumn);

        Assert.Equal("mail", copy.Id);
        Assert.Same(split.Primary, copy.Primary);
        Assert.Same(selected, copy.Secondary);
        Assert.Equal(compactColumn, copy.CompactColumn);
    }

    [Fact]
    public void SecondaryContentIsCheckedAsInANewSplit()
    {
        SplitNode split = new("mail", Stack("list", "a"));

        Assert.Equal("secondary", Assert.Throws<ArgumentNullException>(() => split.WithSecondary(null!)).ParamName);
        Assert.Equal(
            "secondary",
            Assert.Throws<ArgumentNullException>(() => split.WithSecondary(null!, SplitColumn.Primary)).ParamName);
        Assert.Equal("secondary", Assert.Throws<ArgumentException>(() => split.WithSecondary(split)).ParamName);
        Assert.Equal(
            "secondary",
            Assert.Throws<ArgumentException>(() => split.WithSecondary(split, SplitColumn.Secondary)).ParamName);
        Assert.Equal(
            "compactColumn",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => split.WithSecondary(Stack("detail", "b"), (SplitColumn)9)).ParamName);
    }

    // Clearing the selection shows the list: the primary column becomes the compact column, whatever it was.
    [Theory]
    [InlineData(SplitColumn.Primary)]
    [InlineData(SplitColumn.Secondary)]
    public void ASplitWithoutSecondaryContentHasThePrimaryColumnAsItsCompactColumn(SplitColumn compactColumn)
    {
        SplitNode split = new("mail", Stack("list", "a"), Stack("detail", "b"), compactColumn);

        SplitNode copy = split.WithoutSecondary();

        Assert.Equal("mail", copy.Id);
        Assert.Same(split.Primary, copy.Primary);
        Assert.Null(copy.Secondary);
        Assert.Equal(SplitColumn.Primary, copy.CompactColumn);
        Assert.NotNull(split.Secondary);
        Assert.Equal(copy, copy.WithoutSecondary());
    }

    [Fact]
    public void ASplitWithAnotherCompactColumnKeepsItsContent()
    {
        SplitNode split = new("mail", Stack("list", "a"), Stack("detail", "b"));

        SplitNode copy = split.WithCompactColumn(SplitColumn.Primary);

        Assert.Same(split.Primary, copy.Primary);
        Assert.Same(split.Secondary, copy.Secondary);
        Assert.Equal(SplitColumn.Primary, copy.CompactColumn);
        Assert.Equal(SplitColumn.Secondary, split.CompactColumn);
        Assert.Equal(split, copy.WithCompactColumn(SplitColumn.Secondary));
    }

    [Fact]
    public void TheCompactColumnIsCheckedAsInANewSplit()
    {
        SplitNode nothingSelected = new("mail", Stack("list", "a"));

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => nothingSelected.WithCompactColumn(SplitColumn.Secondary));

        Assert.IsNotType<ArgumentOutOfRangeException>(exception);
        Assert.Equal("compactColumn", exception.ParamName);
        Assert.Equal(
            "compactColumn",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => nothingSelected.WithCompactColumn((SplitColumn)9)).ParamName);
    }

    [Fact]
    public void AModalWithAnotherRouteEntryKeepsItsIdAndContent()
    {
        StackNode steps = Stack("steps", "a");
        ModalNode modal = new("checkout", Entry("owner"), steps);
        RouteEntry other = Entry("other");

        ModalNode copy = modal.WithRouteEntry(other);

        Assert.Equal("checkout", copy.Id);
        Assert.Same(other, copy.RouteEntry);
        Assert.Same(steps, copy.Content);
        Assert.Equal("owner", modal.RouteEntry.Id);
        Assert.Equal(
            "routeEntry",
            Assert.Throws<ArgumentNullException>(() => modal.WithRouteEntry(null!)).ParamName);
    }

    [Fact]
    public void AModalWithOtherContentKeepsItsIdAndRouteEntry()
    {
        ModalNode modal = new("checkout", Entry("owner"), Stack("steps", "a", "b"));
        StackNode popped = Stack("steps", "a");

        ModalNode copy = modal.WithContent(popped);

        Assert.Equal("checkout", copy.Id);
        Assert.Same(modal.RouteEntry, copy.RouteEntry);
        Assert.Same(popped, copy.Content);
        Assert.Equal(Stack("steps", "a", "b"), modal.Content);
        Assert.Null(modal.WithContent(null).Content);
        Assert.Equal(
            "content",
            Assert.Throws<ArgumentException>(
                () => modal.WithContent(new SplitNode("split", Stack("list", "a")))).ParamName);
    }

    // The copies compose: a Back inside the selected tab of a host is one line for each level of the tree.
    [Fact]
    public void TheCopiesComposeThroughATree()
    {
        BranchHostNode host = new(
            "tabs",
            [new NavigationBranch("home", Stack("home-stack", "a", "b")), Branch("search")],
            "home");
        var stack = (StackNode)host.SelectedBranch.Content;

        BranchHostNode copy = host.WithBranch(host.SelectedBranch.WithContent(stack.Pop()));

        Assert.Equal(
            new BranchHostNode(
                "tabs",
                [new NavigationBranch("home", Stack("home-stack", "a")), Branch("search")],
                "home"),
            copy);
        Assert.Equal(2, ((StackNode)host.SelectedBranch.Content).Entries.Count);
    }

    private static RouteEntry Entry(string id)
    {
        return new RouteEntry(id, new ProductRoute("42"));
    }

    private static StackNode Stack(string id, params string[] entryIds)
    {
        return new StackNode(id, entryIds.Select(Entry));
    }

    private static NavigationBranch Branch(string id)
    {
        return new NavigationBranch(id, Stack(id + "-stack", "root"));
    }

    private static BranchHostNode Host(string selectedBranchId, string? defaultBranchId, params string[] branchIds)
    {
        return new BranchHostNode("tabs", branchIds.Select(Branch), selectedBranchId, defaultBranchId);
    }
}
