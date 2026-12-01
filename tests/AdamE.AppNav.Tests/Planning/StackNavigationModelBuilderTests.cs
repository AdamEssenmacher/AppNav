using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class StackNavigationModelBuilderTests
{
    [Fact]
    public void ABuiltModelHasTheIdsOfItsWindowAndItsStack()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack").Build();

        Assert.Equal("main", model.WindowId);
        Assert.Equal("main-stack", model.StackId);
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
        Exception exception = Assert.Throws(
            exceptionType, () => new StackNavigationModelBuilder(windowId!, stackId!));

        Assert.Equal(paramName, ((ArgumentException)exception).ParamName);
    }

    [Fact]
    public void AModelWithNoMappingsIsValidAndMapsNoRoute()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack").Build();

        Assert.False(model.Maps(new HomeRoute()));
    }

    [Fact]
    public void MapReturnsItsBuilder()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");

        Assert.Same(builder, builder.Map<HomeRoute>(_ => "home"));
        Assert.Same(builder, builder.Map<GameRoute>(game => game.GameId, recipe => recipe.Under(_ => new HomeRoute())));
        Assert.Same(builder, builder.Map<HelpRoute>((_, windowId) => windowId));
        Assert.Same(builder, builder.Map<SearchRoute>((_, windowId) => windowId, null));
    }

    [Fact]
    public void AnEntryIdFunctionThatIsNullIsRejected()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");

        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(() => builder.Map((Func<HomeRoute, string>)null!)).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map((Func<HomeRoute, string>)null!, _ => { })).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map((Func<HomeRoute, string, string>)null!)).ParamName);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map((Func<HomeRoute, string, string>)null!, _ => { })).ParamName);
        Assert.False(builder.Build().Maps(new HomeRoute()));
    }

    // A route is shown by the recipe of its exact type, and no route is exactly of an abstract type. The entry id
    // function is checked first, and the recipe function is not called.
    [Fact]
    public void AnAbstractRouteTypeIsRejectedBeforeItsRecipeIsDeclared()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");
        var called = false;

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => builder.Map<ShapeRoute>(_ => "shape", _ => called = true));

        Assert.Equal("TRoute", exception.ParamName);
        Assert.Contains("ShapeRoute", exception.Message, StringComparison.Ordinal);
        Assert.False(called);
        Assert.Equal(
            "entryId",
            Assert.Throws<ArgumentNullException>(() => builder.Map((Func<ShapeRoute, string>)null!)).ParamName);
    }

    [Fact]
    public void ARouteTypeMappedTwiceIsRejectedWhicheverOverloadMapsIt()
    {
        StackNavigationModelBuilder builder = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home");
        var called = false;

        ArgumentException first = Assert.Throws<ArgumentException>(
            () => builder.Map<HomeRoute>(_ => "again", _ => called = true));
        ArgumentException second = Assert.Throws<ArgumentException>(
            () => builder.Map<HomeRoute>((_, windowId) => windowId));

        Assert.Equal("TRoute", first.ParamName);
        Assert.Equal("TRoute", second.ParamName);
        Assert.Contains("HomeRoute", first.Message, StringComparison.Ordinal);
        Assert.False(called);
        Assert.Equal("home", Root(builder.Build(), new HomeRoute()).Id);
    }

    // A recipe function that maps its own route type, on the same builder, makes the outer call the second mapping:
    // it throws the same exception once the function has returned, and the mapping of the function stays.
    [Fact]
    public void ARecipeFunctionThatMapsItsOwnTypeMakesTheOuterCallTheSecondMapping()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => builder.Map<HomeRoute>(_ => "outer", _ => builder.Map<HomeRoute>(_ => "inner")));

        Assert.Equal("TRoute", exception.ParamName);
        Assert.Contains("HomeRoute", exception.Message, StringComparison.Ordinal);
        Assert.Contains("already mapped", exception.Message, StringComparison.Ordinal);
        Assert.Equal("inner", Root(builder.Build(), new HomeRoute()).Id);
    }

    // A call whose recipe function throws maps nothing itself. What the function mapped on the builder before it
    // threw is another call's, and stays: its own route type too, which then cannot be mapped again.
    [Fact]
    public void AMappingThatARecipeFunctionMadeBeforeItThrewStays()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");
        var thrown = new InvalidTimeZoneException("recipe");

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => builder.Map<HomeRoute>(
                _ => "outer",
                _ =>
                {
                    builder.Map<HelpRoute>(_ => "help").Map<HomeRoute>(_ => "inner");
                    throw thrown;
                }));

        Assert.Same(thrown, exception);
        StackNavigationModel model = builder.Build();
        Assert.Equal("inner", Root(model, new HomeRoute()).Id);
        Assert.Equal("help", Root(model, new HelpRoute()).Id);
        Assert.Equal("TRoute", Assert.Throws<ArgumentException>(() => builder.Map<HomeRoute>(_ => "again")).ParamName);
    }

    // An exception from the function that declares a recipe comes out unchanged, and the call maps nothing: where
    // the function mapped nothing itself, the route type is not mapped, and can be mapped again.
    [Fact]
    public void ARecipeFunctionThatThrowsLeavesTheRouteTypeUnmapped()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");
        var thrown = new InvalidTimeZoneException("recipe");

        Assert.Same(
            thrown,
            Assert.Throws<InvalidTimeZoneException>(() => builder.Map<HomeRoute>(_ => "first", _ => throw thrown)));

        Assert.False(builder.Build().Maps(new HomeRoute()));
        builder.Map<HomeRoute>(_ => "second");
        Assert.Equal("second", Root(builder.Build(), new HomeRoute()).Id);
    }

    [Fact]
    public void AParentFunctionThatIsNullIsRejected()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");

        ArgumentNullException exception = Assert.Throws<ArgumentNullException>(
            () => builder.Map<GameRoute>(game => game.GameId, recipe => recipe.Under(null!)));

        Assert.Equal("parent", exception.ParamName);
        Assert.False(builder.Build().Maps(new GameRoute("1")));
    }

    [Fact]
    public void AParentDeclaredTwiceIsRejected()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => builder.Map<GameRoute>(
                game => game.GameId,
                recipe => recipe.Under(_ => new HomeRoute()).Under(_ => new HomeRoute())));

        Assert.Equal("A parent was already declared for this route type.", exception.Message);
        Assert.False(builder.Build().Maps(new GameRoute("1")));
    }

    [Fact]
    public void AScopeOrASlotFunctionThatIsNullIsRejected()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");

        Assert.Equal(
            "scope",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map<HomeRoute>(_ => "home", recipe => recipe.Scope(null!))).ParamName);
        Assert.Equal(
            "slot",
            Assert.Throws<ArgumentNullException>(
                () => builder.Map<HomeRoute>(_ => "home", recipe => recipe.Slot(null!))).ParamName);
        Assert.False(builder.Build().Maps(new HomeRoute()));
    }

    [Fact]
    public void AScopeOrASlotDeclaredTwiceIsRejected()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");

        InvalidOperationException scope = Assert.Throws<InvalidOperationException>(
            () => builder.Map<HomeRoute>(_ => "home", recipe => recipe.Scope(_ => "a").Scope(_ => "a")));
        InvalidOperationException slot = Assert.Throws<InvalidOperationException>(
            () => builder.Map<HomeRoute>(_ => "home", recipe => recipe.Slot(_ => "a").Slot(_ => "a")));

        Assert.Equal("A scope was already declared for this route type.", scope.Message);
        Assert.Equal("A slot was already declared for this route type.", slot.Message);
        Assert.False(builder.Build().Maps(new HomeRoute()));
    }

    // A parent can come along only where the recipe declares one. The parent can be declared before or after, and
    // a recipe that declares none is rejected once its function has returned: the route type is then not mapped.
    [Fact]
    public void ARecipeThatPushesWithAParentItDoesNotDeclareIsRejected()
    {
        var builder = new StackNavigationModelBuilder("main", "main-stack");
        var returned = false;

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => builder.Map<GameRoute>(
                game => game.GameId,
                recipe =>
                {
                    recipe.PushesWithParent();
                    returned = true;
                }));

        Assert.Equal(
            "A recipe that declares PushesWithParent must declare the parent, with Under.", exception.Message);
        Assert.True(returned);
        Assert.False(builder.Build().Maps(new GameRoute("1")));
        builder.Map<GameRoute>(game => game.GameId, recipe => recipe.PushesWithParent().Under(_ => new HomeRoute()));
        Assert.True(builder.Build().Maps(new GameRoute("1")));
    }

    // What a recipe declares without a function can be declared more than once, and every method returns the
    // recipe builder.
    [Fact]
    public void TheMethodsOfARecipeBuilderReturnIt()
    {
        StackRouteRecipeBuilder<GameRoute>? given = null;
        var returned = new List<StackRouteRecipeBuilder<GameRoute>>();

        new StackNavigationModelBuilder("main", "main-stack").Map<GameRoute>(
            game => game.GameId,
            recipe =>
            {
                given = recipe;
                returned.Add(recipe.Scope(game => game.GameId));
                returned.Add(recipe.Slot(_ => "detail"));
                returned.Add(recipe.FromAnyScope());
                returned.Add(recipe.FromAnyScope());
                returned.Add(recipe.ResetsStack());
                returned.Add(recipe.ResetsStack());
                returned.Add(recipe.PushesWithParent());
                returned.Add(recipe.PushesWithParent());
                returned.Add(recipe.Under(_ => new HomeRoute()));
            });

        Assert.NotNull(given);
        Assert.Equal(9, returned.Count);
        Assert.All(returned, builder => Assert.Same(given, builder));
    }

    [Fact]
    public void UnderReturnsItsRecipeBuilder()
    {
        StackRouteRecipeBuilder<GameRoute>? given = null;
        StackRouteRecipeBuilder<GameRoute>? returned = null;

        new StackNavigationModelBuilder("main", "main-stack").Map<GameRoute>(
            game => game.GameId,
            recipe =>
            {
                given = recipe;
                returned = recipe.Under(_ => new HomeRoute());
            });

        Assert.NotNull(given);
        Assert.Same(given, returned);
    }

    // A model is immutable: what is mapped on its builder afterwards is in the next model, not in this one.
    [Fact]
    public void AMappingMadeAfterBuildIsInTheNextModelOnly()
    {
        StackNavigationModelBuilder builder = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home");

        StackNavigationModel first = builder.Build();
        builder.Map<HelpRoute>(_ => "help");
        StackNavigationModel second = builder.Build();

        Assert.NotSame(first, second);
        Assert.True(first.Maps(new HomeRoute()));
        Assert.False(first.Maps(new HelpRoute()));
        Assert.True(second.Maps(new HomeRoute()));
        Assert.True(second.Maps(new HelpRoute()));
    }

    private static RouteEntry Root(StackNavigationModel model, AppRoute route)
    {
        NavigationState state = model.CreateCanonicalState(
            NavigationState.Empty, route, RouteMetadata.Empty, windowId: null);
        return ((StackNode)state.ActiveWindow!.Root!).Entries[0];
    }

    private abstract record ShapeRoute : AppRoute;

    private sealed record HomeRoute : AppRoute;

    private sealed record HelpRoute : AppRoute;

    private sealed record SearchRoute : AppRoute;

    private sealed record GameRoute(string GameId) : AppRoute;
}
