using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class StackNavigationModelTests
{
    private const string Secret = "secret-7f3a";

    private const string TooDeepMessage =
        "The declared shape of a route has more than 64 entries. Recipes must not name each other as parents in a " +
        "circle.";

    private const string BlankIdMessage =
        "The entry id function of a recipe returned an id that is null, empty or only white space.";

    private const string NoParentMessage =
        "The parent function of a recipe returned no route. A route with no parent is mapped without one.";

    private const string UnmappedParentMessage =
        "The parent function of a recipe returned a route that the model does not map. Every route of a declared " +
        "shape is mapped on the builder.";

    private const string SameIdTwiceMessage =
        "Two entries of the declared shape of a route were given the same id. The entry id function of a recipe " +
        "returns different ids for routes that are not equal.";

    private const string OtherWindowMessage =
        "An entry of the declared shape of a route was given an id that an entry of another window has. An id is " +
        "used once in the whole state: an entry id function that takes the id of the window can return a different " +
        "id for each window.";

    private const string OtherRouteMessage =
        "An entry of the declared shape of a route was given an id that the window uses for another route. The " +
        "entry id function of a recipe returns different ids for routes that are not equal.";

    private const string NotMappedMessage =
        "This model does not map the route. A model is asked for a state only for a route it maps.";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");

    [Fact]
    public void AModelMapsARouteByItsExactType()
    {
        INavigationModel model = Games();

        Assert.True(model.Maps(new HomeRoute()));
        Assert.True(model.Maps(new GameRoute("7")));
        Assert.True(model.Maps(new GameRoute("8")));
        Assert.False(model.Maps(new HelpRoute()));
        Assert.False(model.Maps(new SpecialGameRoute("7")));
        Assert.Equal("route", Assert.Throws<ArgumentNullException>(() => model.Maps(null!)).ParamName);
    }

    // A type derived from a mapped type is mapped only where it is mapped itself, and then by its own recipe.
    [Fact]
    public void ADerivedTypeThatIsMappedItselfIsShownByItsOwnRecipe()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<GameRoute>(_ => "game")
            .Map<SpecialGameRoute>(_ => "special")
            .Build();

        NavigationState game = model.CreateCanonicalState(
            NavigationState.Empty, new GameRoute("7"), RouteMetadata.Empty, windowId: null);
        NavigationState special = model.CreateCanonicalState(
            NavigationState.Empty, new SpecialGameRoute("7"), RouteMetadata.Empty, windowId: null);

        Assert.True(model.Maps(new SpecialGameRoute("7")));
        Assert.Equal("game", ((StackNode)game.ActiveWindow!.Root!).Top.Id);
        Assert.Equal("special", ((StackNode)special.ActiveWindow!.Root!).Top.Id);
    }

    // A route with no parent is a root: its declared shape is the route alone. From a state with no window the model
    // makes its own window, with its stack as the root and no modals.
    [Fact]
    public void ARootIsShownAloneInTheModelsWindowWhereTheStateHasNone()
    {
        StackNavigationModel model = Games();
        HomeRoute route = new();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState state = model.CreateCanonicalState(NavigationState.Empty, route, metadata, windowId: null);

        WindowNode window = Assert.Single(state.Windows);
        Assert.Equal("main", window.Id);
        Assert.Equal("main", state.ActiveWindowId);
        Assert.Empty(window.Modals);
        var stack = Assert.IsType<StackNode>(window.Root);
        Assert.Equal("main-stack", stack.Id);
        RouteEntry entry = Assert.Single(stack.Entries);
        Assert.Equal("home", entry.Id);
        Assert.Same(route, entry.Route);
        Assert.Same(metadata, entry.Metadata);
    }

    // The declared shape of a route with a parent is that of the parent with the route on top: the ancestors, the
    // root first, and the route last. The route's entry carries the metadata, and its ancestors' carry none.
    [Fact]
    public void ARouteIsShownOverItsAncestorsWithTheMetadataOnItsOwnEntry()
    {
        StackNavigationModel model = Games();
        MissionRoute route = new("7", "3");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState state = model.CreateCanonicalState(NavigationState.Empty, route, metadata, windowId: null);

        var stack = (StackNode)state.ActiveWindow!.Root!;
        Assert.Equal(["home", "game:7", "game:7:mission:3"], stack.Entries.Select(entry => entry.Id));
        Assert.Equal(new HomeRoute(), stack.Entries[0].Route);
        Assert.Equal(new GameRoute("7"), stack.Entries[1].Route);
        Assert.Same(route, stack.Entries[2].Route);
        Assert.Same(RouteMetadata.Empty, stack.Entries[0].Metadata);
        Assert.Same(RouteMetadata.Empty, stack.Entries[1].Metadata);
        Assert.Same(metadata, stack.Entries[2].Metadata);
    }

    // With no window named, the route is shown in the active window, which need not be the first, and the other
    // windows are kept, the same windows.
    [Fact]
    public void WithNoWindowNamedTheRouteIsShownInTheActiveWindow()
    {
        StackNavigationModel model = Games();
        NavigationState current = TwoWindows().WithActiveWindow("second");

        NavigationState state = model.CreateCanonicalState(
            current, new GameRoute("7"), RouteMetadata.Empty, windowId: null);

        Assert.Equal(["main", "second"], state.Windows.Select(window => window.Id));
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal("second", state.ActiveWindowId);
        Assert.Equal(["home", "game:7"], ((StackNode)state.ActiveWindow!.Root!).Entries.Select(entry => entry.Id));
    }

    // The window the request names is the one the route is shown in, whether or not it is the active one, and it is
    // the active window of the state returned.
    [Fact]
    public void AWindowThatIsNamedIsTheOneThatChangesAndBecomesActive()
    {
        StackNavigationModel model = Games();
        NavigationState current = TwoWindows();

        NavigationState state = model.CreateCanonicalState(
            current, new GameRoute("7"), RouteMetadata.Empty, windowId: "second");

        Assert.Equal("main", current.ActiveWindowId);
        Assert.Equal("second", state.ActiveWindowId);
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal(["home", "game:7"], ((StackNode)state.Windows[1].Root!).Entries.Select(entry => entry.Id));
    }

    // A window id that names no window of the state adds a window under that id, after the others. With no window in
    // the state, the window named is the only one.
    [Fact]
    public void AWindowIdThatNamesNoWindowAddsOneAfterTheOthers()
    {
        StackNavigationModel model = Games();
        NavigationState current = TwoWindows();

        NavigationState added = model.CreateCanonicalState(
            current, new GameRoute("7"), RouteMetadata.Empty, windowId: "third");
        NavigationState only = model.CreateCanonicalState(
            NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: "third");

        Assert.Equal(["main", "second", "third"], added.Windows.Select(window => window.Id));
        Assert.Same(current.Windows[0], added.Windows[0]);
        Assert.Same(current.Windows[1], added.Windows[1]);
        Assert.Equal("third", added.ActiveWindowId);
        Assert.Equal("main-stack", added.ActiveWindow!.Root!.Id);
        Assert.Equal("third", Assert.Single(only.Windows).Id);
    }

    // Whatever the window showed is gone: a root of another kind, what was pushed, and its modals.
    [Fact]
    public void TheDeclaredShapeReplacesWhateverTheWindowShowed()
    {
        StackNavigationModel model = Games();
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new BranchHostNode(
                    "tabs",
                    [new NavigationBranch("one", new StackNode("one", [new RouteEntry("a", new HelpRoute())]))],
                    "one"),
                [new ModalNode("help-modal", new RouteEntry("help", new HelpRoute()))]),
        ]);

        NavigationState state = model.CreateCanonicalState(
            current, new GameRoute("7"), RouteMetadata.Empty, windowId: null);

        WindowNode window = Assert.Single(state.Windows);
        Assert.Empty(window.Modals);
        var stack = Assert.IsType<StackNode>(window.Root);
        Assert.Equal(["home", "game:7"], stack.Entries.Select(entry => entry.Id));
        Assert.Single(current.ActiveWindow!.Modals);
    }

    // The state depends on nothing of the current state but its windows and which is active, so equal arguments give
    // equal states, and the canonical state of a state that already is canonical equals it.
    [Fact]
    public void EqualArgumentsGiveEqualStates()
    {
        StackNavigationModel model = Games();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState first = model.CreateCanonicalState(
            NavigationState.Empty, new MissionRoute("7", "3"), metadata, windowId: null);
        NavigationState second = model.CreateCanonicalState(
            NavigationState.Empty, new MissionRoute("7", "3"), metadata, windowId: null);
        NavigationState again = model.CreateCanonicalState(first, new MissionRoute("7", "3"), metadata, windowId: null);

        Assert.Equal(first, second);
        Assert.Equal(first, again);
    }

    // An entry the window showed under the same id, for an equal route, is the same occurrence. It is put in again
    // with the metadata the declared shape gives it: the route's own entry the metadata given, an ancestor's none.
    [Fact]
    public void AnEntryTheWindowShowedForAnEqualRouteIsPutInAgainWithTheMetadataOfTheDeclaredShape()
    {
        StackNavigationModel model = Games();
        RouteMetadata old = RouteMetadata.Empty.With(Campaign, "winter");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "main-stack",
                    [new RouteEntry("home", new HomeRoute(), old), new RouteEntry("game:7", new GameRoute("7"), old)])),
        ]);

        NavigationState state = model.CreateCanonicalState(current, new GameRoute("7"), metadata, windowId: null);

        var stack = (StackNode)state.ActiveWindow!.Root!;
        Assert.Equal(["home", "game:7"], stack.Entries.Select(entry => entry.Id));
        Assert.Same(RouteMetadata.Empty, stack.Entries[0].Metadata);
        Assert.Same(metadata, stack.Entries[1].Metadata);
    }

    // The same holds where the state has other windows, before or after the one that changes: what they show is
    // not taken for what this window shows.
    [Theory]
    [InlineData("main")]
    [InlineData("second")]
    public void AnEntryTheWindowShowedIsTheSameOccurrenceWhereverItsWindowIsAmongTheOthers(string windowId)
    {
        StackNavigationModel model = Games();
        var shown = new StackNode(
            "main-stack", [new RouteEntry("home", new HomeRoute()), new RouteEntry("game:7", new GameRoute("7"))]);
        var other = new StackNode("b", [new RouteEntry("help", new HelpRoute())]);
        NavigationState current = windowId == "main"
            ? new NavigationState([new WindowNode("main", shown), new WindowNode("second", other)])
            : new NavigationState([new WindowNode("main", other), new WindowNode("second", shown)]);

        NavigationState state = model.CreateCanonicalState(
            current, new GameRoute("7"), RouteMetadata.Empty, windowId);

        Assert.Equal(windowId, state.ActiveWindowId);
        Assert.Equal(["home", "game:7"], ((StackNode)state.ActiveWindow!.Root!).Entries.Select(entry => entry.Id));
    }

    // An id says which occurrence of a route an entry is, so the model refuses to give an entry the id that the
    // window uses for a route that is not equal, wherever in the window that entry is: in its root, whatever kind of
    // node that is, in a modal, or in the content of one.
    [Theory]
    [InlineData("stack")]
    [InlineData("modal")]
    [InlineData("modal content")]
    [InlineData("branch")]
    [InlineData("unselected branch")]
    [InlineData("primary column")]
    [InlineData("secondary column")]
    public void AnIdTheWindowUsesForAnotherRouteIsRefused(string where)
    {
        StackNavigationModel model = Games();
        RouteEntry taken = new("game:7", new GameRoute(Secret));
        var home = new StackNode("main-stack", [new RouteEntry("home", new HomeRoute())]);
        var withIt = new StackNode("with-it", [new RouteEntry("help", new HelpRoute()), taken]);
        WindowNode window = where switch
        {
            "stack" => new WindowNode("main", withIt),
            "modal" => new WindowNode("main", home, [new ModalNode("modal", taken)]),
            "modal content" => new WindowNode(
                "main",
                home,
                [new ModalNode("modal", new RouteEntry("help", new HelpRoute()), new StackNode("m", [taken]))]),
            "branch" => new WindowNode(
                "main",
                new BranchHostNode(
                    "tabs", [new NavigationBranch("one", withIt), new NavigationBranch("two", home)], "one")),
            "unselected branch" => new WindowNode(
                "main",
                new BranchHostNode(
                    "tabs", [new NavigationBranch("one", withIt), new NavigationBranch("two", home)], "two")),
            "primary column" => new WindowNode("main", new SplitNode("split", withIt, home)),
            _ => new WindowNode("main", new SplitNode("split", home, withIt)),
        };

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                new NavigationState([window]), new GameRoute("7"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(OtherRouteMessage, exception.Message);
    }

    // An id is used once in the whole state, so an id that an entry of another window has is refused, also where
    // that entry shows an equal route.
    [Theory]
    [InlineData(null)]
    [InlineData("second")]
    [InlineData("third")]
    public void AnIdThatAnEntryOfAnotherWindowHasIsRefused(string? windowId)
    {
        StackNavigationModel model = Games();
        NavigationState current = new NavigationState(
        [
            new WindowNode("main", new StackNode("main-stack", [new RouteEntry("home", new HomeRoute())])),
            new WindowNode("second", new StackNode("main-stack", [new RouteEntry("other", new HelpRoute())])),
        ]).WithActiveWindow("second");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(current, new GameRoute("7"), RouteMetadata.Empty, windowId));

        Assert.Equal(OtherWindowMessage, exception.Message);
    }

    // Ids are compared ordinally and case-sensitively, as a state compares them: an id that differs only in case is
    // another id, in the window, in another window and within a declared shape, and so is a window id.
    [Fact]
    public void IdsThatDifferOnlyInCaseAreDifferentIds()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "id")
            .Map<GameRoute>(_ => "ID", recipe => recipe.Under(_ => new HomeRoute()))
            .Build();
        var current = new NavigationState(
        [
            new WindowNode("main", new StackNode("a", [new RouteEntry("Id", new HelpRoute())])),
            new WindowNode("second", new StackNode("b", [new RouteEntry("iD", new HelpRoute())])),
        ]);

        NavigationState state = model.CreateCanonicalState(current, new GameRoute("7"), RouteMetadata.Empty, "MAIN");

        Assert.Equal(["main", "second", "MAIN"], state.Windows.Select(window => window.Id));
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal(["id", "ID"], ((StackNode)state.ActiveWindow!.Root!).Entries.Select(entry => entry.Id));
    }

    // A window whose id differs only in case from the one named is another window, so an id one of its entries has is
    // refused, although the entry shows an equal route.
    [Fact]
    public void AWindowWhoseIdDiffersOnlyInCaseIsAnotherWindow()
    {
        StackNavigationModel model = Games();
        var current = new NavigationState(
            [new WindowNode("main", new StackNode("main-stack", [new RouteEntry("home", new HomeRoute())]))]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(current, new HomeRoute(), RouteMetadata.Empty, "MAIN"));

        Assert.Equal(OtherWindowMessage, exception.Message);
    }

    // An entry id function that takes the id of the window keeps the ids of two windows apart, so both can show the
    // same route. It is given the id of the window the route is shown in, for the route and for its ancestors.
    [Fact]
    public void AnEntryIdFunctionThatTakesTheWindowIdLetsTwoWindowsShowTheSameRoute()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>((_, windowId) => $"{windowId}:home")
            .Map<GameRoute>(
                (game, windowId) => $"{windowId}:game:{game.GameId}",
                recipe => recipe.Under(_ => new HomeRoute()))
            .Build();

        NavigationState one = model.CreateCanonicalState(
            NavigationState.Empty, new GameRoute("7"), RouteMetadata.Empty, windowId: null);
        NavigationState two = model.CreateCanonicalState(one, new GameRoute("7"), RouteMetadata.Empty, "second");

        Assert.Equal(
            ["main:home", "main:game:7"], ((StackNode)two.Windows[0].Root!).Entries.Select(entry => entry.Id));
        Assert.Equal(
            ["second:home", "second:game:7"], ((StackNode)two.Windows[1].Root!).Entries.Select(entry => entry.Id));
        Assert.Same(one.Windows[0], two.Windows[0]);
    }

    [Fact]
    public void TwoEntriesOfADeclaredShapeWithTheSameIdAreRefused()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => Secret)
            .Map<GameRoute>(_ => Secret, recipe => recipe.Under(_ => new HomeRoute()))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new GameRoute(Secret), RouteMetadata.Empty, windowId: null));

        Assert.Equal(SameIdTwiceMessage, exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void AnEntryIdThatIsMissingOrBlankIsRefused(string? entryId)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => entryId!)
            .Map<GameRoute>(game => game.GameId, recipe => recipe.Under(_ => new HomeRoute()))
            .Build();

        InvalidOperationException ofTheRoute = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: null));
        InvalidOperationException ofAnAncestor = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new GameRoute("7"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(BlankIdMessage, ofTheRoute.Message);
        Assert.Equal(BlankIdMessage, ofAnAncestor.Message);
    }

    [Fact]
    public void AParentFunctionThatReturnsNoRouteIsRefused()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<GameRoute>(game => game.GameId, recipe => recipe.Under(_ => null!))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new GameRoute(Secret), RouteMetadata.Empty, windowId: null));

        Assert.Equal(NoParentMessage, exception.Message);
    }

    // Whether a parent is mapped is found when a declared shape is made. A route of a type derived from a mapped
    // type is not mapped either.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AParentThatTheModelDoesNotMapIsRefused(bool derived)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<GameRoute>(game => game.GameId)
            .Map<MissionRoute>(
                mission => mission.MissionId,
                recipe => recipe.Under(mission => derived ? new SpecialGameRoute(mission.GameId) : new HelpRoute()))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new MissionRoute(Secret, Secret), RouteMetadata.Empty, windowId: null));

        Assert.Equal(UnmappedParentMessage, exception.Message);
    }

    // A declared shape has at most 64 entries: 63 levels over home are shown, and 64 are refused.
    [Fact]
    public void ADeclaredShapeOfMoreThanSixtyFourEntriesIsRefused()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<LevelRoute>(
                level => $"level:{level.Depth}",
                recipe => recipe.Under(level => level.Depth > 1 ? new LevelRoute(level.Depth - 1) : new HomeRoute()))
            .Build();

        NavigationState deepest = model.CreateCanonicalState(
            NavigationState.Empty, new LevelRoute(63), RouteMetadata.Empty, windowId: null);
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new LevelRoute(64), RouteMetadata.Empty, windowId: null));

        var stack = (StackNode)deepest.ActiveWindow!.Root!;
        Assert.Equal(64, stack.Entries.Count);
        Assert.Equal("home", stack.Entries[0].Id);
        Assert.Equal("level:1", stack.Entries[1].Id);
        Assert.Equal("level:63", stack.Top.Id);
        Assert.Equal(TooDeepMessage, exception.Message);
    }

    // Recipes that name each other as parents in a circle never reach a root, and are found by the same bound.
    [Fact]
    public void RecipesThatNameEachOtherInACircleAreRefused()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<GameRoute>(game => game.GameId, recipe => recipe.Under(game => new MissionRoute(game.GameId, "1")))
            .Map<MissionRoute>(
                mission => mission.MissionId, recipe => recipe.Under(mission => new GameRoute(mission.GameId)))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new GameRoute(Secret), RouteMetadata.Empty, windowId: null));

        Assert.Equal(TooDeepMessage, exception.Message);
    }

    // An exception from a function of a recipe is not the model's: it comes out unchanged.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExceptionFromAFunctionOfARecipeComesOutUnchanged(bool fromTheParentFunction)
    {
        var thrown = new InvalidTimeZoneException("recipe");
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<GameRoute>(
                game => fromTheParentFunction ? game.GameId : throw thrown,
                recipe => recipe.Under(_ => fromTheParentFunction ? throw thrown : new HomeRoute()))
            .Build();

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new GameRoute("7"), RouteMetadata.Empty, windowId: null));

        Assert.Same(thrown, exception);
    }

    // Routes are compared with the Equals of the app's route where the window has an entry under one of the new ids,
    // and an exception it throws comes out unchanged.
    [Fact]
    public void AnExceptionFromTheEqualsOfARouteComesOutUnchanged()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<ThrowingRoute>(_ => "throwing")
            .Build();
        var current = new NavigationState(
            [new WindowNode("main", new StackNode("main-stack", [new RouteEntry("throwing", new ThrowingRoute())]))]);

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => model.CreateCanonicalState(current, new ThrowingRoute(), RouteMetadata.Empty, windowId: null));

        Assert.Same(ThrowingRoute.Thrown, exception);
    }

    // Whether two routes are equal is asked of the route of the entry that is there, given the route of the declared
    // shape, once.
    [Fact]
    public void TheRouteOfTheEntryThatIsThereIsAskedWhetherTheRoutesAreEqual()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<AskedRoute>(_ => "asked")
            .Build();
        AskedRoute there = new();
        AskedRoute declared = new();
        var current = new NavigationState(
            [new WindowNode("main", new StackNode("main-stack", [new RouteEntry("asked", there)]))]);

        NavigationState state = model.CreateCanonicalState(current, declared, RouteMetadata.Empty, windowId: null);

        Assert.Equal(1, there.TimesAsked);
        Assert.Equal(0, declared.TimesAsked);
        Assert.Same(declared, ((StackNode)state.ActiveWindow!.Root!).Top.Route);
    }

    [Fact]
    public void TheArgumentsOfTheCanonicalStateAreCheckedInOrder()
    {
        StackNavigationModel model = Games();
        NavigationState state = NavigationState.Empty;
        RouteMetadata none = RouteMetadata.Empty;

        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(() => model.CreateCanonicalState(null!, null!, null!, " ")).ParamName);
        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(() => model.CreateCanonicalState(state, null!, null!, " ")).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentNullException>(
                () => model.CreateCanonicalState(state, new HelpRoute(), null!, " ")).ParamName);
        ArgumentException window = Assert.Throws<ArgumentException>(
            () => model.CreateCanonicalState(state, new HelpRoute(), none, " "));
        ArgumentException empty = Assert.Throws<ArgumentException>(
            () => model.CreateCanonicalState(state, new HomeRoute(), none, string.Empty));
        ArgumentException route = Assert.Throws<ArgumentException>(
            () => model.CreateCanonicalState(state, new HelpRoute(), none, "main"));

        Assert.Equal("windowId", window.ParamName);
        Assert.Equal("windowId", empty.ParamName);
        Assert.Equal("route", route.ParamName);
        Assert.StartsWith(NotMappedMessage, route.Message, StringComparison.Ordinal);
    }

    // Contextual changes are not built yet: the model declines every change, from any state.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void EveryContextualChangeIsDeclined(ContextualChange change)
    {
        StackNavigationModel model = Games();
        NavigationState shown = model.CreateCanonicalState(
            NavigationState.Empty, new GameRoute("7"), RouteMetadata.Empty, windowId: null);

        Assert.Null(model.TryCreateContextualState(shown, new MissionRoute("7", "3"), RouteMetadata.Empty, change));
        Assert.Null(
            model.TryCreateContextualState(NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, change));
    }

    [Fact]
    public void TheArgumentsOfAContextualChangeAreCheckedInOrder()
    {
        StackNavigationModel model = Games();
        NavigationState state = NavigationState.Empty;
        RouteMetadata none = RouteMetadata.Empty;
        var undefined = (ContextualChange)2;

        Assert.Equal(
            "currentState",
            Assert.Throws<ArgumentNullException>(
                () => model.TryCreateContextualState(null!, null!, null!, undefined)).ParamName);
        Assert.Equal(
            "route",
            Assert.Throws<ArgumentNullException>(
                () => model.TryCreateContextualState(state, null!, null!, undefined)).ParamName);
        Assert.Equal(
            "metadata",
            Assert.Throws<ArgumentNullException>(
                () => model.TryCreateContextualState(state, new HelpRoute(), null!, undefined)).ParamName);
        ArgumentOutOfRangeException change = Assert.Throws<ArgumentOutOfRangeException>(
            () => model.TryCreateContextualState(state, new HelpRoute(), none, undefined));
        ArgumentException route = Assert.Throws<ArgumentException>(
            () => model.TryCreateContextualState(state, new HelpRoute(), none, ContextualChange.Push));

        Assert.Equal("change", change.ParamName);
        Assert.Equal(undefined, change.ActualValue);
        Assert.Equal("route", route.ParamName);
        Assert.StartsWith(NotMappedMessage, route.Message, StringComparison.Ordinal);
    }

    // A model for games: home is the root, a game is shown over home, and a mission over its game.
    private static StackNavigationModel Games()
    {
        return new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<GameRoute>(game => $"game:{game.GameId}", recipe => recipe.Under(_ => new HomeRoute()))
            .Map<MissionRoute>(
                mission => $"game:{mission.GameId}:mission:{mission.MissionId}",
                recipe => recipe.Under(mission => new GameRoute(mission.GameId)))
            .Build();
    }

    // Two windows that show something the model above did not make, under ids it does not use.
    private static NavigationState TwoWindows()
    {
        return new NavigationState(
        [
            new WindowNode("main", new StackNode("a", [new RouteEntry("help-1", new HelpRoute())])),
            new WindowNode("second", new StackNode("b", [new RouteEntry("help-2", new HelpRoute())])),
        ]);
    }

    private sealed record HomeRoute : AppRoute;

    private sealed record HelpRoute : AppRoute;

    private record GameRoute(string GameId) : AppRoute;

    private sealed record SpecialGameRoute(string GameId) : GameRoute(GameId);

    private sealed record MissionRoute(string GameId, string MissionId) : AppRoute;

    private sealed record LevelRoute(int Depth) : AppRoute;

    // A route that counts how often it is asked whether it equals another, and says that it does.
    private sealed record AskedRoute : AppRoute
    {
        public int TimesAsked { get; private set; }

        public bool Equals(AskedRoute? other)
        {
            TimesAsked++;
            return true;
        }

        public override int GetHashCode()
        {
            return 0;
        }
    }

    private sealed record ThrowingRoute : AppRoute
    {
        public static readonly InvalidTimeZoneException Thrown = new("equals");

        public bool Equals(ThrowingRoute? other)
        {
            throw Thrown;
        }

        public override int GetHashCode()
        {
            return 0;
        }
    }
}
