using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class BranchHostNavigationModelBuilderTests
{
    private const string Secret = "secret-7f3a";

    [Fact]
    public void ABuiltModelHasTheIdsOfItsWindowAndItsHost()
    {
        BranchHostNavigationModel model = Builder().Build();

        Assert.Equal("main", model.WindowId);
        Assert.Equal("tabs", model.HostId);
    }

    [Theory]
    [InlineData(null, "tabs", "windowId", typeof(ArgumentNullException))]
    [InlineData("", "tabs", "windowId", typeof(ArgumentException))]
    [InlineData(" \t", "tabs", "windowId", typeof(ArgumentException))]
    [InlineData("main", null, "hostId", typeof(ArgumentNullException))]
    [InlineData("main", "", "hostId", typeof(ArgumentException))]
    [InlineData("main", " ", "hostId", typeof(ArgumentException))]
    [InlineData(null, null, "windowId", typeof(ArgumentNullException))]
    [InlineData(" ", null, "windowId", typeof(ArgumentException))]
    public void AnIdThatIsMissingOrBlankIsRejectedTheWindowIdFirst(
        string? windowId, string? hostId, string paramName, Type exceptionType)
    {
        Exception exception = Assert.Throws(
            exceptionType, () => new BranchHostNavigationModelBuilder(windowId!, hostId!));

        Assert.Equal(paramName, ((ArgumentException)exception).ParamName);
    }

    // A branch host has at least one branch, so a builder with none builds no model, with or without a mapping
    // attempted. Once a branch is declared the same builder builds one.
    [Fact]
    public void ABuilderWithNoBranchBuildsNoModel()
    {
        var builder = new BranchHostNavigationModelBuilder("main", "tabs");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Equal(
            "No branch is declared on this builder. A branch host has at least one branch: declare one with Branch.",
            exception.Message);
        Assert.NotNull(builder.Branch("home", _ => new HomeRoute()).Build());
    }

    [Fact]
    public void AModelWithNoMappingsIsValidAndMapsNoRoute()
    {
        BranchHostNavigationModel model = Builder().Build();

        Assert.False(model.Maps(new HomeRoute()));
    }

    [Fact]
    public void TheMethodsOfABuilderReturnIt()
    {
        var builder = new BranchHostNavigationModelBuilder("main", "tabs");

        Assert.Same(builder, builder.Branch("home", _ => new HomeRoute()));
        Assert.Same(builder, builder.DefaultBranch("home"));
        Assert.Same(builder, builder.Map<HomeRoute>("home", _ => "home"));
        Assert.Same(
            builder,
            builder.Map<ItemRoute>("home", item => item.ItemId, recipe => recipe.Under(_ => new HomeRoute())));
        Assert.Same(builder, builder.Map<HelpRoute>("home", (_, windowId) => windowId));
        Assert.Same(builder, builder.Map<SearchRoute>("home", (_, windowId) => windowId, null));
    }

    // The id of a branch is checked for null and white space first, then the root function for null, then whether
    // the id is already declared. A branch that is rejected is not declared.
    [Fact]
    public void TheArgumentsOfABranchAreCheckedInOrder()
    {
        BranchHostNavigationModelBuilder builder = Builder().Map<HomeRoute>("home", _ => "home");

        Assert.Equal(
            "branchId", Assert.Throws<ArgumentNullException>(() => builder.Branch(null!, null!)).ParamName);
        Assert.Equal("branchId", Assert.Throws<ArgumentException>(() => builder.Branch(string.Empty, null!)).ParamName);
        Assert.Equal("branchId", Assert.Throws<ArgumentException>(() => builder.Branch(" \t", null!)).ParamName);
        Assert.Equal("root", Assert.Throws<ArgumentNullException>(() => builder.Branch("home", null!)).ParamName);
        Assert.Equal("root", Assert.Throws<ArgumentNullException>(() => builder.Branch("other", null!)).ParamName);
        Assert.Equal(["home"], BranchIds(builder));
    }

    // An id names one branch. The message does not contain the id, and the branch that was declared first stays.
    [Fact]
    public void ABranchDeclaredTwiceIsRejected()
    {
        BranchHostNavigationModelBuilder builder = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch(Secret, _ => new HomeRoute())
            .Map<HomeRoute>(Secret, _ => "first");

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => builder.Branch(Secret, _ => new HelpRoute()));

        Assert.Equal("branchId", exception.ParamName);
        Assert.StartsWith(
            "A branch with this id is already declared on this builder. Ids are compared ordinally and " +
            "case-sensitively.",
            exception.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, exception.Message, StringComparison.Ordinal);
        Assert.Equal([Secret], BranchIds(builder));
    }

    // Ids are compared ordinally and case-sensitively, and kept exactly as given.
    [Fact]
    public void BranchIdsThatDifferOnlyInCaseOrWhiteSpaceAreDifferentBranches()
    {
        BranchHostNavigationModelBuilder builder = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("HOME", _ => new HelpRoute())
            .Branch(" home", _ => new SearchRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<HelpRoute>("HOME", _ => "help")
            .Map<SearchRoute>(" home", _ => "search");

        Assert.Equal(["home", "HOME", " home"], BranchIds(builder));
        Assert.Equal("branchId", Assert.Throws<ArgumentException>(() => builder.DefaultBranch("Home")).ParamName);
        Assert.Equal(
            "branchId", Assert.Throws<ArgumentException>(() => builder.Map<ItemRoute>("home ", _ => "item")).ParamName);
    }

    // The default branch is one that is already declared. The id is checked first, then whether a default branch
    // was already named, and the message does not contain the id.
    [Fact]
    public void TheDefaultBranchIsADeclaredBranchAndIsNamedOnce()
    {
        BranchHostNavigationModelBuilder builder = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("help", _ => new HelpRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<HelpRoute>("help", _ => "help");

        Assert.Equal("branchId", Assert.Throws<ArgumentNullException>(() => builder.DefaultBranch(null!)).ParamName);
        Assert.Equal("branchId", Assert.Throws<ArgumentException>(() => builder.DefaultBranch(" ")).ParamName);
        ArgumentException undeclared = Assert.Throws<ArgumentException>(() => builder.DefaultBranch(Secret));
        Assert.Null(Host(builder).DefaultBranchId);

        builder.DefaultBranch("help");
        InvalidOperationException twice = Assert.Throws<InvalidOperationException>(
            () => builder.DefaultBranch("home"));
        InvalidOperationException same = Assert.Throws<InvalidOperationException>(
            () => builder.DefaultBranch("help"));

        Assert.Equal("branchId", undeclared.ParamName);
        Assert.StartsWith(
            "No branch with this id is declared on this builder. A branch is declared, with Branch, before it is " +
            "named. Ids are compared ordinally and case-sensitively.",
            undeclared.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, undeclared.Message, StringComparison.Ordinal);
        Assert.Equal("A default branch was already named on this builder.", twice.Message);
        Assert.Equal(twice.Message, same.Message);
        Assert.Equal("branchId", Assert.Throws<ArgumentException>(() => builder.DefaultBranch(Secret)).ParamName);
        Assert.Equal("branchId", Assert.Throws<ArgumentNullException>(() => builder.DefaultBranch(null!)).ParamName);
        Assert.Equal("help", Host(builder).DefaultBranchId);
    }

    // A branch is declared before it is named: one that is declared afterwards does not make an earlier call good.
    [Fact]
    public void ABranchIsDeclaredBeforeItIsNamed()
    {
        var builder = new BranchHostNavigationModelBuilder("main", "tabs");

        ArgumentException mapped = Assert.Throws<ArgumentException>(
            () => builder.Map<HomeRoute>("home", _ => "home"));
        ArgumentException named = Assert.Throws<ArgumentException>(() => builder.DefaultBranch("home"));
        builder.Branch("home", _ => new HomeRoute());

        Assert.Equal("branchId", mapped.ParamName);
        Assert.Equal("branchId", named.ParamName);
        Assert.False(builder.Build().Maps(new HomeRoute()));
        Assert.Null(Host(builder.Map<HomeRoute>("home", _ => "home")).DefaultBranchId);
    }

    // The checks of a mapping are made in order: the branch id for null and white space, the entry id function for
    // null, whether the branch is declared, whether the type is abstract, whether it is mapped. All are made before
    // the recipe function is called.
    [Fact]
    public void TheArgumentsOfAMappingAreCheckedInOrder()
    {
        BranchHostNavigationModelBuilder builder = Builder().Map<HomeRoute>("home", _ => "home");
        var called = false;
        Action<BranchHostRouteRecipeBuilder<ShapeRoute>> shape = _ => called = true;
        Action<BranchHostRouteRecipeBuilder<HomeRoute>> home = _ => called = true;

        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map(null!, (Func<ShapeRoute, string>)null!, shape)).ParamName);
        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentException>(() => builder.Map(" ", (Func<ShapeRoute, string>)null!, shape)).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map(Secret, (Func<ShapeRoute, string>)null!, shape)).ParamName);
        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentException>(
                () => builder.Map(" ", (Func<ShapeRoute, string, string>)null!, shape)).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map(Secret, (Func<ShapeRoute, string, string>)null!, shape)).ParamName);
        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentException>(() => builder.Map(Secret, (_, id) => id, shape)).ParamName);
        Assert.Equal(
            "TRoute", Assert.Throws<ArgumentException>(() => builder.Map("home", (_, id) => id, shape)).ParamName);
        Assert.Equal(
            "TRoute", Assert.Throws<ArgumentException>(() => builder.Map("home", (_, id) => id, home)).ParamName);
        ArgumentException undeclared = Assert.Throws<ArgumentException>(
            () => builder.Map(Secret, _ => "shape", shape));
        ArgumentException isAbstract = Assert.Throws<ArgumentException>(
            () => builder.Map("home", _ => "shape", shape));
        ArgumentException undeclaredForAMappedType = Assert.Throws<ArgumentException>(
            () => builder.Map(Secret, _ => "again", home));
        ArgumentException mapped = Assert.Throws<ArgumentException>(() => builder.Map("home", _ => "again", home));

        Assert.Equal("branchId", undeclared.ParamName);
        Assert.DoesNotContain(Secret, undeclared.Message, StringComparison.Ordinal);
        Assert.Equal("TRoute", isAbstract.ParamName);
        Assert.Contains("ShapeRoute", isAbstract.Message, StringComparison.Ordinal);
        Assert.Contains("abstract", isAbstract.Message, StringComparison.Ordinal);
        Assert.Equal("branchId", undeclaredForAMappedType.ParamName);
        Assert.Equal("TRoute", mapped.ParamName);
        Assert.Contains("HomeRoute", mapped.Message, StringComparison.Ordinal);
        Assert.Contains("already mapped", mapped.Message, StringComparison.Ordinal);
        Assert.False(called);
    }

    [Fact]
    public void AnEntryIdFunctionOrABranchIdThatIsNullIsRejectedByEveryOverload()
    {
        BranchHostNavigationModelBuilder builder = Builder();

        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(() => builder.Map("home", (Func<HomeRoute, string>)null!)).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map("home", (Func<HomeRoute, string>)null!, _ => { })).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map("home", (Func<HomeRoute, string, string>)null!)).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map("home", (Func<HomeRoute, string, string>)null!, _ => { })).ParamName);
        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentNullException>(() => builder.Map<HomeRoute>(null!, _ => "home")).ParamName);
        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentNullException>(() => builder.Map<HomeRoute>(null!, _ => "home", _ => { })).ParamName);
        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentNullException>(() => builder.Map<HomeRoute>(null!, (_, id) => id)).ParamName);
        Assert.Equal(
            "branchId",
            Assert.Throws<ArgumentException>(() => builder.Map<HomeRoute>(" ", (_, id) => id, _ => { })).ParamName);
        Assert.False(builder.Build().Maps(new HomeRoute()));
    }

    [Fact]
    public void ARouteTypeMappedTwiceIsRejectedWhicheverOverloadAndBranchMapsIt()
    {
        BranchHostNavigationModelBuilder builder = Builder()
            .Branch("help", _ => new HelpRoute())
            .Map<HelpRoute>("help", _ => "help")
            .Map<HomeRoute>("home", _ => "home");

        ArgumentException first = Assert.Throws<ArgumentException>(
            () => builder.Map<HomeRoute>("home", _ => "again", _ => { }));
        ArgumentException second = Assert.Throws<ArgumentException>(
            () => builder.Map<HomeRoute>("help", (_, windowId) => windowId));

        Assert.Equal("TRoute", first.ParamName);
        Assert.Equal("TRoute", second.ParamName);
        Assert.Equal("home", Root(builder, new HomeRoute()).Id);
    }

    // A recipe function that maps its own route type, on the same builder, makes the outer call the second mapping:
    // it throws the same exception once the function has returned, and the mapping of the function stays.
    [Fact]
    public void ARecipeFunctionThatMapsItsOwnTypeMakesTheOuterCallTheSecondMapping()
    {
        BranchHostNavigationModelBuilder builder = Builder();

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => builder.Map<HomeRoute>("home", _ => "outer", _ => builder.Map<HomeRoute>("home", _ => "inner")));

        Assert.Equal("TRoute", exception.ParamName);
        Assert.Contains("HomeRoute", exception.Message, StringComparison.Ordinal);
        Assert.Contains("already mapped", exception.Message, StringComparison.Ordinal);
        Assert.Equal("inner", Root(builder, new HomeRoute()).Id);
    }

    // A call whose recipe function throws maps nothing itself, so its route type can be mapped again. What the
    // function declared on the builder before it threw is another call's, and stays.
    [Fact]
    public void ARecipeFunctionThatThrowsLeavesItsRouteTypeUnmappedAndWhatItDeclaredInPlace()
    {
        BranchHostNavigationModelBuilder builder = Builder();
        var thrown = new InvalidTimeZoneException("configure");

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => builder.Map<HomeRoute>(
                "home",
                _ => "outer",
                _ =>
                {
                    builder.Branch("help", _ => new HelpRoute()).Map<HelpRoute>("help", _ => "help");
                    throw thrown;
                }));

        Assert.Same(thrown, exception);
        Assert.False(builder.Build().Maps(new HomeRoute()));
        Assert.True(builder.Build().Maps(new HelpRoute()));
        Assert.Equal(["home", "help"], BranchIds(builder.Map<HomeRoute>("home", _ => "home")));
    }

    [Fact]
    public void AParentFunctionThatIsNullIsRejected()
    {
        BranchHostNavigationModelBuilder builder = Builder();

        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => builder.Map<HomeRoute>("home", _ => "home", recipe => recipe.Under(null!)));

        Assert.Equal("parent", exception.ParamName);
        Assert.False(builder.Build().Maps(new HomeRoute()));
    }

    [Fact]
    public void AParentDeclaredTwiceIsRejected()
    {
        BranchHostNavigationModelBuilder builder = Builder().Map<HomeRoute>("home", _ => "home");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => builder.Map<ItemRoute>(
                "home",
                item => item.ItemId,
                recipe => recipe.Under(_ => new HomeRoute()).Under(_ => new HomeRoute())));

        Assert.Equal("A parent was already declared for this route type.", exception.Message);
        Assert.False(builder.Build().Maps(new ItemRoute("1")));
    }

    [Fact]
    public void ASlotFunctionThatIsNullIsRejected()
    {
        BranchHostNavigationModelBuilder builder = Builder();

        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => builder.Map<HomeRoute>("home", _ => "home", recipe => recipe.Slot(null!)));

        Assert.Equal("slot", exception.ParamName);
        Assert.False(builder.Build().Maps(new HomeRoute()));
    }

    [Fact]
    public void ASlotDeclaredTwiceIsRejected()
    {
        BranchHostNavigationModelBuilder builder = Builder();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => builder.Map<HomeRoute>("home", _ => "home", recipe => recipe.Slot(_ => "a").Slot(_ => "a")));

        Assert.Equal("A slot was already declared for this route type.", exception.Message);
        Assert.False(builder.Build().Maps(new HomeRoute()));
    }

    // A recipe that says its parent comes along declares the parent, before or after. One that does not is rejected
    // once its function has returned, and its route type is not mapped. Declaring it twice is the same as once.
    [Fact]
    public void ARecipeThatPushesWithAParentItDoesNotDeclareIsRejected()
    {
        BranchHostNavigationModelBuilder builder = Builder().Map<HomeRoute>("home", _ => "home");
        var returned = false;

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => builder.Map<ItemRoute>(
                "home",
                item => item.ItemId,
                recipe =>
                {
                    recipe.PushesWithParent();
                    returned = true;
                }));
        builder.Map<HelpRoute>(
            "home", _ => "help", recipe => recipe.PushesWithParent().Under(_ => new HomeRoute()).PushesWithParent());
        builder.Map<SearchRoute>(
            "home", (_, id) => id, recipe => recipe.Under(_ => new HomeRoute()).PushesWithParent());

        Assert.Equal(
            "A recipe that declares PushesWithParent must declare the parent, with Under.", exception.Message);
        Assert.True(returned);
        Assert.False(builder.Build().Maps(new ItemRoute("1")));
        Assert.True(builder.Build().Maps(new HelpRoute()));
        Assert.True(builder.Build().Maps(new SearchRoute()));
        Assert.Throws<InvalidOperationException>(
            () => builder.Map<ItemRoute>("home", (_, id) => id, recipe => recipe.PushesWithParent()));
    }

    [Fact]
    public void TheMethodsOfARecipeBuilderReturnIt()
    {
        BranchHostRouteRecipeBuilder<ItemRoute>? given = null;
        var returned = new List<BranchHostRouteRecipeBuilder<ItemRoute>>();

        Builder().Map<ItemRoute>(
            "home",
            item => item.ItemId,
            recipe =>
            {
                given = recipe;
                returned.Add(recipe.Under(_ => new HomeRoute()));
                returned.Add(recipe.Slot(_ => "slot"));
                returned.Add(recipe.PushesWithParent());
            });

        Assert.NotNull(given);
        Assert.Equal(3, returned.Count);
        Assert.All(returned, builder => Assert.Same(given, builder));
    }

    // A model has what was declared when it was built: a branch, a mapping and a default branch that are declared
    // afterwards are in the next model only.
    [Fact]
    public void WhatIsDeclaredAfterBuildIsInTheNextModelOnly()
    {
        BranchHostNavigationModelBuilder builder = Builder().Map<HomeRoute>("home", _ => "home");

        BranchHostNavigationModel first = builder.Build();
        builder.Branch("help", _ => new HelpRoute()).Map<HelpRoute>("help", _ => "help").DefaultBranch("help");
        BranchHostNavigationModel second = builder.Build();

        var before = (BranchHostNode)first.CreateCanonicalState(
            NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: null).ActiveWindow!.Root!;
        var after = (BranchHostNode)second.CreateCanonicalState(
            NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: null).ActiveWindow!.Root!;
        Assert.False(first.Maps(new HelpRoute()));
        Assert.True(second.Maps(new HelpRoute()));
        Assert.Equal(["home"], before.Branches.Select(branch => branch.Id));
        Assert.Null(before.DefaultBranchId);
        Assert.Equal(["home", "help"], after.Branches.Select(branch => branch.Id));
        Assert.Equal("help", after.DefaultBranchId);
    }

    // A builder with one branch, home, whose root is home.
    private static BranchHostNavigationModelBuilder Builder()
    {
        return new BranchHostNavigationModelBuilder("main", "tabs").Branch("home", _ => new HomeRoute());
    }

    // The host a model of the builder makes for home, which the builder maps to its first branch.
    private static BranchHostNode Host(BranchHostNavigationModelBuilder builder)
    {
        NavigationState state = builder.Build().CreateCanonicalState(
            NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: null);
        return (BranchHostNode)state.ActiveWindow!.Root!;
    }

    private static IEnumerable<string> BranchIds(BranchHostNavigationModelBuilder builder)
    {
        return Host(builder).Branches.Select(branch => branch.Id);
    }

    private static RouteEntry Root(BranchHostNavigationModelBuilder builder, AppRoute route)
    {
        NavigationState state = builder.Build().CreateCanonicalState(
            NavigationState.Empty, route, RouteMetadata.Empty, windowId: null);
        var host = (BranchHostNode)state.ActiveWindow!.Root!;
        return ((StackNode)host.SelectedBranch.Content).Entries[0];
    }

    private abstract record ShapeRoute : AppRoute;

    private sealed record HomeRoute : AppRoute;

    private sealed record HelpRoute : AppRoute;

    private sealed record SearchRoute : AppRoute;

    private sealed record ItemRoute(string ItemId) : AppRoute;
}
