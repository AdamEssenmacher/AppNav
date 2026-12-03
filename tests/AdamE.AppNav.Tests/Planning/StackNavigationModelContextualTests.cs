using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class StackNavigationModelContextualTests
{
    private const string TooDeepMessage =
        "A stack of more than 64 entries would be made for a route. Recipes must not name each other as parents " +
        "in a circle.";

    private const string BlankIdMessage =
        "The entry id function of a recipe returned an id that is null, empty or only white space.";

    private const string UnmappedParentMessage =
        "The parent function of a recipe returned a route that the model does not map. Every parent is mapped on " +
        "the builder.";

    private const string SameIdTwiceMessage =
        "Two entries made for a route were given the same id. The entry id function of a recipe returns different " +
        "ids for routes that are not equal.";

    private const string OtherWindowMessage =
        "An entry made for a route was given an id that an entry of another window has. An id is used once in the " +
        "whole state: an entry id function that takes the id of the window can return a different id for each " +
        "window.";

    private const string OtherRouteMessage =
        "An entry made for a route was given an id that the window uses for another route. The entry id function " +
        "of a recipe returns different ids for routes that are not equal.";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteMetadata Spring = RouteMetadata.Empty.With(Campaign, "spring");

    // A push adds the route on top, in the active window. The entries that were there are carried over, the same
    // entries, the new entry carries the metadata, and the other windows are kept, the same windows.
    [Fact]
    public void APushAddsTheRouteOnTopOfTheStackOfTheActiveWindow()
    {
        StackNavigationModel model = Games();
        NavigationState current = Shown(model, new GameRoute("7")).AddWindow(Other("second"));
        GameRoute route = new("8");

        NavigationState? state = model.TryCreateContextualState(current, route, Spring, ContextualChange.Push);

        Assert.NotNull(state);
        Assert.Equal("main", state.ActiveWindowId);
        Assert.Same(current.Windows[1], state.Windows[1]);
        StackNode before = Stack(current);
        StackNode after = Stack(state);
        Assert.Equal("main-stack", after.Id);
        Assert.Equal(["home", "game:7", "game:8"], Ids(after));
        Assert.Same(before.Entries[0], after.Entries[0]);
        Assert.Same(before.Entries[1], after.Entries[1]);
        Assert.Same(route, after.Top.Route);
        Assert.Same(Spring, after.Top.Metadata);
        Assert.Equal(["home", "game:7"], Ids(before));
    }

    // The change is made where the app is, which is the active window, whichever of the windows that is.
    [Fact]
    public void AChangeIsMadeInTheActiveWindowWhicheverItIs()
    {
        StackNavigationModel model = Games();
        NavigationState current = new NavigationState([Other("first")])
            .AddWindow(new WindowNode("second", new StackNode("main-stack", [new RouteEntry("home", new HomeRoute())])))
            .WithActiveWindow("second");

        NavigationState? state = model.TryCreateContextualState(
            current, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.NotNull(state);
        Assert.Equal("second", state.ActiveWindowId);
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal(["home", "game:7"], Ids(Stack(state)));
    }

    // A replace puts the route in place of the top, which can be the root of the stack.
    [Fact]
    public void AReplacePutsTheRouteInPlaceOfTheTop()
    {
        StackNavigationModel model = Games();
        NavigationState current = Shown(model, new GameRoute("7"));

        NavigationState? state = model.TryCreateContextualState(
            current, new GameRoute("8"), Spring, ContextualChange.ReplaceTop);
        NavigationState? root = model.TryCreateContextualState(
            Shown(model, new HomeRoute()), new HelpRoute(), Spring, ContextualChange.ReplaceTop);

        Assert.Equal(["home", "game:8"], Ids(Stack(state!)));
        Assert.Same(Stack(current).Entries[0], Stack(state!).Entries[0]);
        Assert.Same(Spring, Stack(state!).Top.Metadata);
        Assert.Equal(["help"], Ids(Stack(root!)));
        Assert.Same(Spring, Stack(root!).Top.Metadata);
    }

    // An entry for an equal route under another id is treated as any other entry is: where it is above the entry
    // whose place is taken, it is gone with the others above that entry.
    [Fact]
    public void AnEntryForAnEqualRouteUnderAnotherIdIsGoneWhereItIsAboveThePlaceThatIsTaken()
    {
        StackNavigationModel model = Games();
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "main-stack",
                    [
                        new RouteEntry("home", new HomeRoute()),
                        new RouteEntry("game:7", new GameRoute("7")),
                        new RouteEntry("restored/game:7", new GameRoute("7")),
                    ])),
        ]);

        NavigationState? state = model.TryCreateContextualState(
            current, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.NotNull(state);
        Assert.Equal(["home", "game:7"], Ids(Stack(state)));
    }

    // An entry is found by its id or its slot, never by its route. An entry that shows an equal route under another
    // id, as in a state the model did not make, is another occurrence. With nothing under it that the route takes
    // the place of, it stays, and the route is added as well, and so is a parent that comes along. Where it has the
    // slot of the route, the route takes its place.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEntryForAnEqualRouteUnderAnotherIdIsAnotherOccurrence(bool withASlot)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<GameRoute>(
                game => $"game:{game.GameId}",
                recipe => recipe.Under(_ => new HomeRoute()).Slot(_ => withASlot ? "game" : null))
            .Map<MissionRoute>(
                mission => $"game:{mission.GameId}:mission:{mission.MissionId}",
                recipe => recipe.Under(mission => new GameRoute(mission.GameId)).PushesWithParent())
            .Build();
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "main-stack",
                    [new RouteEntry("home", new HomeRoute()), new RouteEntry("restored/game:7", new GameRoute("7"))])),
        ]);

        NavigationState? game = model.TryCreateContextualState(
            current, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? mission = model.TryCreateContextualState(
            current, new MissionRoute("7", "3"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.NotNull(game);
        Assert.NotNull(mission);
        Assert.Equal(withASlot ? ["home", "game:7"] : ["home", "restored/game:7", "game:7"], Ids(Stack(game)));
        Assert.Equal(
            withASlot
                ? ["home", "game:7", "game:7:mission:3"]
                : ["home", "restored/game:7", "game:7", "game:7:mission:3"],
            Ids(Stack(mission)));
    }

    // A route whose entry is in the stack already is not added a second time: its entry is put in again with the
    // metadata given, under the id it had. Where no lower entry matches, the stack goes back to that entry, and what
    // was above it is gone.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void ARouteThatIsInTheStackIsGoneBackTo(ContextualChange change)
    {
        StackNavigationModel model = Games();
        NavigationState current = Shown(model, new MissionRoute("7", "3"));
        GameRoute route = new("7");

        NavigationState? state = model.TryCreateContextualState(current, route, Spring, change);

        StackNode after = Stack(state!);
        Assert.Equal(["home", "game:7"], Ids(after));
        Assert.Same(Stack(current).Entries[0], after.Entries[0]);
        Assert.Same(route, after.Top.Route);
        Assert.Same(Spring, after.Top.Metadata);
    }

    // A push of the route that is on top keeps the stack as long as it was, with the metadata given on the top. A
    // replace does the same: the top is taken off, and the route is put on.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void TheRouteThatIsOnTopIsPutInAgainWithTheMetadataGiven(ContextualChange change)
    {
        StackNavigationModel model = Games();
        NavigationState current = Shown(model, new GameRoute("7"));

        NavigationState? state = model.TryCreateContextualState(current, new GameRoute("7"), Spring, change);

        Assert.Equal(["home", "game:7"], Ids(Stack(state!)));
        Assert.Same(Spring, Stack(state!).Top.Metadata);
        Assert.Same(RouteMetadata.Empty, Stack(current).Top.Metadata);
    }

    // The model changes only a stack of its own with no modal over it: a stack with the id of its stack whose
    // entries all show routes it maps. Anything else it declines, by returning null.
    [Theory]
    [InlineData("no window")]
    [InlineData("no root")]
    [InlineData("branch host")]
    [InlineData("split")]
    [InlineData("another stack id")]
    [InlineData("stack id in another case")]
    [InlineData("unmapped root")]
    [InlineData("unmapped entry")]
    [InlineData("unmapped entry in the middle")]
    [InlineData("modal")]
    public void AChangeIsDeclinedWhereTheActiveWindowDoesNotShowAStackOfTheModel(string shows)
    {
        StackNavigationModel model = Games();
        var own = new StackNode("main-stack", [new RouteEntry("home", new HomeRoute())]);
        var unmapped = new RouteEntry("search", new SearchRoute());
        NavigationState current = shows switch
        {
            "no window" => NavigationState.Empty,
            "no root" => new NavigationState([new WindowNode("main")]),
            "branch host" => new NavigationState(
                [new WindowNode("main", new BranchHostNode("tabs", [new NavigationBranch("one", own)], "one"))]),
            "split" => new NavigationState([new WindowNode("main", new SplitNode("split", own))]),
            "another stack id" => new NavigationState([new WindowNode("main", own.WithEntries(own.Entries))])
                .WithWindow(new WindowNode("main", new StackNode("other-stack", own.Entries))),
            "stack id in another case" => new NavigationState(
                [new WindowNode("main", new StackNode("MAIN-STACK", own.Entries))]),
            "unmapped root" => new NavigationState(
                [new WindowNode("main", new StackNode("main-stack", [unmapped, .. own.Entries]))]),
            "unmapped entry" => new NavigationState([new WindowNode("main", own.Push(unmapped))]),
            "unmapped entry in the middle" => new NavigationState(
                [new WindowNode("main", own.Push(unmapped).Push(new RouteEntry("help", new HelpRoute())))]),
            _ => new NavigationState([new WindowNode("main", own, [new ModalNode("modal", unmapped)])]),
        };

        Assert.Null(
            model.TryCreateContextualState(current, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(
                current, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.ReplaceTop));
    }

    // What a window that is not the active one shows does not make the model decline.
    [Fact]
    public void WhatAnotherWindowShowsDoesNotMakeTheModelDecline()
    {
        StackNavigationModel model = Games();
        NavigationState current = Shown(model, new HomeRoute()).AddWindow(
            new WindowNode(
                "second",
                new SplitNode("split", new StackNode("x", [new RouteEntry("search", new SearchRoute())])),
                [new ModalNode("modal", new RouteEntry("search-modal", new SearchRoute()))]));

        NavigationState? state = model.TryCreateContextualState(
            current, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["home", "game:7"], Ids(Stack(state!)));
        Assert.Same(current.Windows[1], state!.Windows[1]);
    }

    // The scope of a stack is the scope of the route of its root. A route is added only where its scope is that
    // scope: a mission of the same game is, and a mission of another game is declined, for either change.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void ARouteOfAnotherScopeIsDeclined(ContextualChange change)
    {
        StackNavigationModel model = ScopedGames();
        NavigationState current = Shown(model, new MissionRoute("7", "1"));

        NavigationState? same = model.TryCreateContextualState(
            current, new MissionRoute("7", "2"), RouteMetadata.Empty, change);
        NavigationState? other = model.TryCreateContextualState(
            current, new MissionRoute("8", "2"), RouteMetadata.Empty, change);

        Assert.NotNull(same);
        Assert.Equal("game:7:mission:2", Stack(same).Top.Id);
        Assert.Null(other);
    }

    // Having no scope is a scope like any other. A route with none is declined in a stack that has one, a route
    // with one is declined in a stack that has none, and the routes that have none are in one scope together,
    // whether their recipe declares no scope or its function returns null.
    [Fact]
    public void HavingNoScopeIsAScopeLikeAnyOther()
    {
        StackNavigationModel model = ScopedGames();
        NavigationState inAGame = Shown(model, new GameRoute("7"));
        NavigationState inNoScope = Shown(model, new SettingsRoute());

        Assert.Null(
            model.TryCreateContextualState(
                inAGame, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(
                inNoScope, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push));
        NavigationState? together = model.TryCreateContextualState(
            inNoScope, new AboutRoute(), RouteMetadata.Empty, ContextualChange.Push);
        Assert.Equal(["settings", "about"], Ids(Stack(together!)));
    }

    // An empty scope is a scope, and not the same as none.
    [Fact]
    public void AnEmptyScopeIsNotTheSameAsNoScope()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HelpRoute>(_ => "help", recipe => recipe.Scope(_ => string.Empty))
            .Map<AboutRoute>(_ => "about", recipe => recipe.Scope(_ => string.Empty))
            .Build();

        Assert.Null(
            model.TryCreateContextualState(
                Shown(model, new HomeRoute()), new HelpRoute(), RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(
                Shown(model, new HelpRoute()), new HomeRoute(), RouteMetadata.Empty, ContextualChange.Push));
        Assert.NotNull(
            model.TryCreateContextualState(
                Shown(model, new HelpRoute()), new AboutRoute(), RouteMetadata.Empty, ContextualChange.Push));
    }

    // The scope is asked of the root before a top that is the root is taken off, so a route replaces a root only
    // where its scope is that of the root.
    [Fact]
    public void ARootIsReplacedOnlyByARouteOfItsScope()
    {
        StackNavigationModel model = ScopedGames();
        NavigationState current = Shown(model, new GameRoute("7"));

        Assert.Null(
            model.TryCreateContextualState(
                current, new GameRoute("8"), RouteMetadata.Empty, ContextualChange.ReplaceTop));
        NavigationState? help = model.TryCreateContextualState(
            current, new HelpRoute(), RouteMetadata.Empty, ContextualChange.ReplaceTop);
        Assert.Equal(["help"], Ids(Stack(help!)));
    }

    // When no recipe declares a scope, the incoming route and the stack always pass the scope check.
    [Fact]
    public void AModelThatDeclaresNoScopesPutsAllItsRoutesInOneScope()
    {
        StackNavigationModel model = Games();

        NavigationState? state = model.TryCreateContextualState(
            Shown(model, new MissionRoute("7", "1")), new HelpRoute(), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["home", "game:7", "game:7:mission:1", "help"], Ids(Stack(state!)));
    }

    [Fact]
    public void ScopesAreComparedOrdinallyAndCaseSensitively()
    {
        StackNavigationModel model = ScopedGames();

        Assert.Null(
            model.TryCreateContextualState(
                Shown(model, new GameRoute("a")), new MissionRoute("A", "1"), RouteMetadata.Empty,
                ContextualChange.Push));
    }

    // A route whose recipe says so is added whatever the scope of the stack. The scope of the stack stays that of
    // its root, so what is over such a route does not change it, and where such a route is the root, its own scope
    // is the scope of the stack.
    [Fact]
    public void ARouteFromAnyScopeIsAddedToAStackOfAnyScope()
    {
        StackNavigationModel model = ScopedGames();
        NavigationState inAGame = Shown(model, new GameRoute("7"));

        NavigationState? withHelp = model.TryCreateContextualState(
            inAGame, new HelpRoute(), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? overHelp = model.TryCreateContextualState(
            withHelp!, new MissionRoute("7", "1"), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState helpAlone = Shown(model, new HelpRoute());

        Assert.Equal(["game:7", "help"], Ids(Stack(withHelp!)));
        Assert.Equal(["game:7", "help", "game:7:mission:1"], Ids(Stack(overHelp!)));
        Assert.Null(
            model.TryCreateContextualState(
                withHelp!, new MissionRoute("8", "1"), RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(
                helpAlone, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push));
        Assert.NotNull(
            model.TryCreateContextualState(
                helpAlone, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push));
    }

    // Where a route that is shown from any scope is the root of a stack, the scope its recipe declares is the scope of
    // that stack.
    [Fact]
    public void TheScopeOfARootThatIsShownFromAnyScopeIsTheScopeOfItsStack()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HubRoute>(_ => "hub", recipe => recipe.Scope(_ => "play").FromAnyScope())
            .Map<InboxRoute>(_ => "inbox", recipe => recipe.Scope(_ => "play"))
            .Map<SettingsRoute>(_ => "settings")
            .Build();
        NavigationState current = Shown(model, new HubRoute());

        NavigationState? inbox = model.TryCreateContextualState(
            current, new InboxRoute(), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["hub", "inbox"], Ids(Stack(inbox!)));
        Assert.Null(
            model.TryCreateContextualState(current, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push));
    }

    // A route whose recipe says so gives the stack its declared shape, whatever the stack held and whichever change
    // was asked for. Home is shown alone here, where a push would have put it over the help screen.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void ARouteThatResetsTheStackGivesItTheDeclaredShape(ContextualChange change)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home", recipe => recipe.ResetsStack())
            .Map<HelpRoute>(_ => "help")
            .Map<SettingsRoute>(_ => "settings")
            .Map<GameRoute>(
                game => $"game:{game.GameId}", recipe => recipe.Under(_ => new HomeRoute()).ResetsStack())
            .Build();
        NavigationState current = model.TryCreateContextualState(
            Shown(model, new HelpRoute()), new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push)!;

        NavigationState? home = model.TryCreateContextualState(current, new HomeRoute(), Spring, change);
        NavigationState? game = model.TryCreateContextualState(current, new GameRoute("7"), Spring, change);

        Assert.Equal(["help", "settings"], Ids(Stack(current)));
        RouteEntry alone = Assert.Single(Stack(home!).Entries);
        Assert.Equal("home", alone.Id);
        Assert.Same(Spring, alone.Metadata);
        Assert.Equal(["home", "game:7"], Ids(Stack(game!)));
        Assert.Same(RouteMetadata.Empty, Stack(game!).Entries[0].Metadata);
        Assert.Same(Spring, Stack(game!).Top.Metadata);
        Assert.Equal("main-stack", Stack(game!).Id);
    }

    // Resetting the stack is still a contextual change: it is declined where the scope does not allow it, and where
    // the window does not show a stack of the model.
    [Fact]
    public void ARouteThatResetsTheStackIsStillDeclinedWhereAChangeCannotBeMade()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home", recipe => recipe.Scope(_ => "home").ResetsStack())
            .Map<HelpRoute>(_ => "help")
            .Build();
        NavigationState help = Shown(model, new HelpRoute());
        NavigationState underAModal = help.WithWindow(
            help.ActiveWindow!.PushModal(new ModalNode("modal", new RouteEntry("search", new SearchRoute()))));
        NavigationState home = Shown(model, new HomeRoute());
        NavigationState homeUnderAModal = home.WithWindow(
            home.ActiveWindow!.PushModal(new ModalNode("modal", new RouteEntry("search", new SearchRoute()))));

        Assert.Null(model.TryCreateContextualState(help, new HomeRoute(), RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(underAModal, new HomeRoute(), RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(
                homeUnderAModal, new HomeRoute(), RouteMetadata.Empty, ContextualChange.Push));
        Assert.NotNull(
            model.TryCreateContextualState(home, new HomeRoute(), RouteMetadata.Empty, ContextualChange.Push));
    }

    // A reset makes its entries for the active window, and the rules for ids hold for them: an entry id function
    // that takes the window id is given the id of that window, and an id that another window has is refused.
    [Fact]
    public void AResetMakesItsEntriesForTheActiveWindowUnderTheRulesForIds()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>((_, windowId) => $"{windowId}:home", recipe => recipe.ResetsStack())
            .Map<HelpRoute>((_, windowId) => $"{windowId}:help")
            .Map<SettingsRoute>(_ => "settings", recipe => recipe.ResetsStack())
            .Build();
        NavigationState current = Shown(model, new SettingsRoute())
            .AddWindow(
                new WindowNode("second", new StackNode("main-stack", [new RouteEntry("second:help", new HelpRoute())])))
            .WithActiveWindow("second");

        NavigationState? home = model.TryCreateContextualState(
            current, new HomeRoute(), RouteMetadata.Empty, ContextualChange.Push);
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(
                current, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push));

        Assert.Equal(["second:home"], Ids(Stack(home!)));
        Assert.Equal(OtherWindowMessage, exception.Message);
    }

    // A route whose recipe says so brings its parent along: the two are added together, the parent under the route
    // and with no metadata. The declared shape is not changed by that.
    [Fact]
    public void ARouteThatPushesWithItsParentBringsTheParentAlong()
    {
        StackNavigationModel model = Purchases();
        NavigationState current = model.TryCreateContextualState(
            Shown(model, new HubRoute()), new InboxRoute(), RouteMetadata.Empty, ContextualChange.Push)!;
        PurchaseRoute route = new();

        NavigationState? pushed = model.TryCreateContextualState(current, route, Spring, ContextualChange.Push);
        NavigationState? replaced = model.TryCreateContextualState(
            current, route, Spring, ContextualChange.ReplaceTop);

        Assert.Equal(["hub", "inbox", "slots", "purchase"], Ids(Stack(pushed!)));
        Assert.Same(RouteMetadata.Empty, Stack(pushed!).Entries[2].Metadata);
        Assert.Same(Spring, Stack(pushed!).Top.Metadata);
        Assert.Same(route, Stack(pushed!).Top.Route);
        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(replaced!)));
        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(Shown(model, route))));
    }

    // Where the parent is in the stack already, it is put in again, with the metadata the model gives a parent, which
    // is none, and the route is added over it. Where no lower entry matches one of the two, the stack goes back to it.
    [Fact]
    public void AParentThatIsInTheStackIsGoneBackTo()
    {
        StackNavigationModel model = Purchases();
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "main-stack",
                    [
                        new RouteEntry("hub", new HubRoute()),
                        new RouteEntry("slots", new SlotsRoute(), Spring),
                        new RouteEntry("inbox", new InboxRoute()),
                    ])),
        ]);

        NavigationState? state = model.TryCreateContextualState(
            current, new PurchaseRoute(), Spring, ContextualChange.Push);

        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(state!)));
        Assert.Same(Stack(current).Entries[0], Stack(state!).Entries[0]);
        Assert.Same(RouteMetadata.Empty, Stack(state!).Entries[1].Metadata);
        Assert.Same(Spring, Stack(state!).Top.Metadata);
    }

    // The entries are put in together, in place of the lowest entry that has the id or the slot of one of them. So
    // the parent comes along also where the route itself takes the place of an entry that was there, by its slot or
    // by its id, and a parent takes a place by its slot as the route does.
    [Fact]
    public void TheParentComesAlongWhereverTheRouteOrTheParentTakesAPlace()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HubRoute>(_ => "hub")
            .Map<InboxRoute>(_ => "inbox")
            .Map<SlotsRoute>(_ => "slots", recipe => recipe.Slot(_ => "side"))
            .Map<SettingsRoute>(_ => "settings", recipe => recipe.Slot(_ => "side"))
            .Map<OfferRoute>(_ => "offer", recipe => recipe.Slot(_ => "detail"))
            .Map<PurchaseRoute>(
                _ => "purchase",
                recipe => recipe.Under(_ => new SlotsRoute()).PushesWithParent().Slot(_ => "detail"))
            .Build();
        RouteEntry hub = new("hub", new HubRoute());
        RouteEntry inbox = new("inbox", new InboxRoute());

        NavigationState? bySlotOfTheRoute = Push(model, [hub, new RouteEntry("offer", new OfferRoute(null)), inbox]);
        NavigationState? byIdOfTheRoute = Push(model, [hub, new RouteEntry("purchase", new PurchaseRoute()), inbox]);
        NavigationState? bySlotOfTheParent = Push(
            model, [hub, new RouteEntry("settings", new SettingsRoute()), inbox]);
        NavigationState? onTop = Push(model, [hub, inbox]);
        NavigationState? routeBelowTheParent = Push(
            model,
            [hub, new RouteEntry("purchase", new PurchaseRoute()), new RouteEntry("slots", new SlotsRoute()), inbox]);
        NavigationState? parentBelowTheRouteSlot = Push(
            model,
            [hub, new RouteEntry("slots", new SlotsRoute()), inbox, new RouteEntry("offer", new OfferRoute(null))]);

        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(bySlotOfTheRoute!)));
        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(byIdOfTheRoute!)));
        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(bySlotOfTheParent!)));
        Assert.Equal(["hub", "inbox", "slots", "purchase"], Ids(Stack(onTop!)));
        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(routeBelowTheParent!)));
        Assert.Equal(["hub", "slots", "purchase"], Ids(Stack(parentBelowTheRouteSlot!)));

        static NavigationState? Push(StackNavigationModel model, RouteEntry[] entries)
        {
            var current = new NavigationState([new WindowNode("main", new StackNode("main-stack", entries))]);
            return model.TryCreateContextualState(
                current, new PurchaseRoute(), RouteMetadata.Empty, ContextualChange.Push);
        }
    }

    // A parent whose own recipe brings its parent along brings it too, and no further than the recipes say.
    [Fact]
    public void AParentThatPushesWithItsOwnParentBringsThatAlongToo()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HubRoute>(_ => "hub", recipe => recipe.Under(_ => new HomeRoute()))
            .Map<SlotsRoute>(_ => "slots", recipe => recipe.PushesWithParent().Under(_ => new HubRoute()))
            .Map<PurchaseRoute>(_ => "purchase", recipe => recipe.Under(_ => new SlotsRoute()).PushesWithParent())
            .Map<HelpRoute>(_ => "help")
            .Build();

        NavigationState? state = model.TryCreateContextualState(
            Shown(model, new HelpRoute()), new PurchaseRoute(), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["help", "hub", "slots", "purchase"], Ids(Stack(state!)));
    }

    [Fact]
    public void AParentAndChildWithTheSameSlotAreAddedTogether()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<SlotsRoute>(_ => "slots", recipe => recipe.Slot(_ => "detail"))
            .Map<PurchaseRoute>(
                _ => "purchase", recipe => recipe.Under(_ => new SlotsRoute()).PushesWithParent().Slot(_ => "detail"))
            .Build();

        NavigationState? state = model.TryCreateContextualState(
            Shown(model, new HomeRoute()), new PurchaseRoute(), Spring, ContextualChange.Push);

        Assert.Equal(["home", "slots", "purchase"], Ids(Stack(state!)));
    }

    [Fact]
    public void ReplacingTheOnlyEntrySkipsTheIncomingSlot()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HelpRoute>(_ => "help", recipe => recipe.Slot(_ => throw new InvalidOperationException()))
            .Build();

        NavigationState? state = model.TryCreateContextualState(
            Shown(model, new HomeRoute()), new HelpRoute(), Spring, ContextualChange.ReplaceTop);

        Assert.Equal(["help"], Ids(Stack(state!)));
    }

    [Fact]
    public void AParentMatchingTheRootSkipsTheChildSlot()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HelpRoute>(
                _ => "help",
                recipe => recipe.Under(_ => new HomeRoute()).PushesWithParent()
                    .Slot(_ => throw new InvalidOperationException()))
            .Build();

        NavigationState? state = model.TryCreateContextualState(
            Shown(model, new HomeRoute()), new HelpRoute(), Spring, ContextualChange.Push);

        Assert.Equal(["home", "help"], Ids(Stack(state!)));
    }

    // An entry that is added takes the place of the entry that has its slot, and what was above that entry is gone.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void AnEntryTakesThePlaceOfTheEntryThatHasItsSlot(ContextualChange change)
    {
        StackNavigationModel model = Shop();
        NavigationState current = model.TryCreateContextualState(
            Shown(model, new ProductRoute("1")), new ReviewsRoute("1"), RouteMetadata.Empty, ContextualChange.Push)!;

        NavigationState? state = model.TryCreateContextualState(current, new ProductRoute("2"), Spring, change);

        Assert.Equal(["catalog", "product:1", "reviews:1"], Ids(Stack(current)));
        Assert.Equal(["catalog", "product:2"], Ids(Stack(state!)));
        Assert.Same(Stack(current).Entries[0], Stack(state!).Entries[0]);
        Assert.Same(Spring, Stack(state!).Top.Metadata);
    }

    // A route with no slot takes no entry's place by its slot, whether its recipe declares none or its function
    // returns null, and slots are compared ordinally and case-sensitively.
    [Fact]
    public void ARouteWithNoSlotOrAnotherSlotIsAddedOnTop()
    {
        StackNavigationModel model = Shop();
        NavigationState current = Shown(model, new ProductRoute("1"));

        NavigationState? reviews = model.TryCreateContextualState(
            current, new ReviewsRoute("1"), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? noSlot = model.TryCreateContextualState(
            current, new OfferRoute(null), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? otherCase = model.TryCreateContextualState(
            current, new OfferRoute("DETAIL"), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? sameSlot = model.TryCreateContextualState(
            current, new OfferRoute("detail"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["catalog", "product:1", "reviews:1"], Ids(Stack(reviews!)));
        Assert.Equal(["catalog", "product:1", "offer"], Ids(Stack(noSlot!)));
        Assert.Equal(["catalog", "product:1", "offer"], Ids(Stack(otherCase!)));
        Assert.Equal(["catalog", "offer"], Ids(Stack(sameSlot!)));
    }

    // An empty slot is a slot, and ids are compared case-sensitively: an entry whose id differs only in case from the
    // one that is added is another entry, and is not gone back to.
    [Fact]
    public void AnEmptySlotIsASlotAndAnIdInAnotherCaseIsAnotherId()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HelpRoute>(_ => "help", recipe => recipe.Slot(_ => string.Empty))
            .Map<AboutRoute>(_ => "about", recipe => recipe.Slot(_ => string.Empty))
            .Map<SettingsRoute>(_ => "HOME")
            .Build();
        NavigationState help = model.TryCreateContextualState(
            Shown(model, new HomeRoute()), new HelpRoute(), RouteMetadata.Empty, ContextualChange.Push)!;

        NavigationState? about = model.TryCreateContextualState(
            help, new AboutRoute(), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? settings = model.TryCreateContextualState(
            help, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["home", "about"], Ids(Stack(about!)));
        Assert.Equal(["home", "help", "HOME"], Ids(Stack(settings!)));
    }

    // Where several entries have the id or the slot, the lowest is the one whose place is taken.
    [Fact]
    public void TheLowestEntryThatHasTheSlotOrTheIdIsTheOneWhosePlaceIsTaken()
    {
        StackNavigationModel model = Shop();
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "main-stack",
                    [
                        new RouteEntry("catalog", new CatalogRoute()),
                        new RouteEntry("product:1", new ProductRoute("1")),
                        new RouteEntry("product:2", new ProductRoute("2")),
                        new RouteEntry("product:3", new ProductRoute("3")),
                    ])),
        ]);

        NavigationState? bySlot = model.TryCreateContextualState(
            current, new ProductRoute("4"), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? byId = model.TryCreateContextualState(
            current, new ProductRoute("3"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["catalog", "product:4"], Ids(Stack(bySlot!)));
        Assert.Equal(["catalog", "product:3"], Ids(Stack(byId!)));
    }

    // An id is used once in the whole state, so an entry that is added under an id that an entry of another window
    // has is refused. An entry id function that takes the id of the window is given the id of the active window.
    [Fact]
    public void AnAddedEntryWithAnIdOfAnotherWindowIsRefusedUnlessItsIdHoldsTheWindowId()
    {
        StackNavigationModel model = Games();
        NavigationState current = Shown(model, new HomeRoute()).AddWindow(
            new WindowNode("second", new StackNode("x", [new RouteEntry("game:7", new GameRoute("7"))])));
        StackNavigationModel aware = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>((_, windowId) => $"{windowId}:home")
            .Map<GameRoute>((game, windowId) => $"{windowId}:game:{game.GameId}")
            .Build();
        NavigationState two = Shown(aware, new GameRoute("7")).AddWindow(
            new WindowNode("second", new StackNode("main-stack", [new RouteEntry("second:home", new HomeRoute())])))
            .WithActiveWindow("second");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(
                current, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push));
        NavigationState? state = aware.TryCreateContextualState(
            two, new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(OtherWindowMessage, exception.Message);
        Assert.Equal(["second:home", "second:game:7"], Ids(Stack(state!)));
        Assert.Equal(["main:game:7"], Ids((StackNode)state!.Windows[0].Root!));
    }

    // Every entry that is made is checked, the parent that comes along too, also where the parent and the route
    // have one slot between them.
    [Fact]
    public void AParentThatComesAlongWithAnIdOfAnotherWindowIsRefused()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HubRoute>(_ => "hub")
            .Map<SlotsRoute>(_ => "slots", recipe => recipe.Slot(_ => "detail"))
            .Map<PurchaseRoute>(
                _ => "purchase",
                recipe => recipe.Under(_ => new SlotsRoute()).PushesWithParent().Slot(_ => "detail"))
            .Build();
        NavigationState current = Shown(model, new HubRoute()).AddWindow(
            new WindowNode("second", new StackNode("x", [new RouteEntry("slots", new SlotsRoute())])));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(
                current, new PurchaseRoute(), RouteMetadata.Empty, ContextualChange.Push));

        Assert.Equal(OtherWindowMessage, exception.Message);
    }

    // An id says which occurrence of a route an entry is, so an entry is not added under the id that the stack uses
    // for a route that is not equal, whether that entry is the one whose place is taken or is taken off. The
    // test after this one covers an entry that is gone because a lower entry's place is taken.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void AnAddedEntryWithAnIdTheStackUsesForAnotherRouteIsRefused(ContextualChange change)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<GameRoute>(_ => "game")
            .Build();
        NavigationState current = model.TryCreateContextualState(
            Shown(model, new HomeRoute()), new GameRoute("7"), RouteMetadata.Empty, ContextualChange.Push)!;

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(current, new GameRoute("8"), RouteMetadata.Empty, change));

        Assert.Equal(OtherRouteMessage, exception.Message);
    }

    // An id of a route that is not equal is refused also where its entry is above the one whose place is taken.
    // Here the help screen is lower and has the slot, and the game that has the id is above it. Settings is the top,
    // so that a replace takes off neither.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void AnAddedEntryWithTheIdOfAnotherRouteAboveThePlaceTakenIsRefused(ContextualChange change)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HelpRoute>(_ => "help", recipe => recipe.Slot(_ => "detail"))
            .Map<GameRoute>(_ => "game", recipe => recipe.Slot(_ => "detail"))
            .Map<SettingsRoute>(_ => "settings")
            .Build();
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "main-stack",
                    [
                        new RouteEntry("home", new HomeRoute()),
                        new RouteEntry("help", new HelpRoute()),
                        new RouteEntry("game", new GameRoute("7")),
                        new RouteEntry("settings", new SettingsRoute()),
                    ])),
        ]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(current, new GameRoute("8"), RouteMetadata.Empty, change));

        Assert.Equal(OtherRouteMessage, exception.Message);

        // The place taken is that of the lower entry: a game that is equal is put there.
        NavigationState? equal = model.TryCreateContextualState(
            current, new GameRoute("7"), RouteMetadata.Empty, change);
        Assert.Equal(["home", "game"], Ids(Stack(equal!)));
    }

    // The entries that are carried over, the same entries, are not asked whether their routes equal themselves.
    [Fact]
    public void AnEntryThatIsCarriedOverIsNotAskedWhetherItsRouteIsEqual()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<AskedRoute>(_ => "asked")
            .Map<HelpRoute>(_ => "help")
            .Build();
        AskedRoute there = new();
        var current = new NavigationState(
            [new WindowNode("main", new StackNode("main-stack", [new RouteEntry("asked", there)]))]);

        NavigationState? state = model.TryCreateContextualState(
            current, new HelpRoute(), RouteMetadata.Empty, ContextualChange.Push);

        Assert.Equal(["asked", "help"], Ids(Stack(state!)));
        Assert.Equal(0, there.TimesAsked);
    }

    // Going back to an entry asks the route of the entry that is there whether the routes are equal, once.
    [Fact]
    public void TheRouteOfTheEntryThatIsGoneBackToIsAskedWhetherTheRoutesAreEqual()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<AskedRoute>(_ => "asked")
            .Build();
        AskedRoute there = new();
        AskedRoute given = new();
        var current = new NavigationState(
            [new WindowNode("main", new StackNode("main-stack", [new RouteEntry("asked", there)]))]);

        NavigationState? state = model.TryCreateContextualState(current, given, Spring, ContextualChange.Push);

        Assert.Same(given, Stack(state!).Top.Route);
        Assert.Equal(1, there.TimesAsked);
        Assert.Equal(0, given.TimesAsked);
    }

    [Fact]
    public void TwoAddedEntriesWithTheSameIdAreRefused()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HubRoute>(_ => "hub")
            .Map<SlotsRoute>(_ => "same", recipe => recipe.Under(_ => new HubRoute()))
            .Map<PurchaseRoute>(_ => "same", recipe => recipe.Under(_ => new SlotsRoute()).PushesWithParent())
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(
                Shown(model, new HubRoute()), new PurchaseRoute(), RouteMetadata.Empty, ContextualChange.Push));

        Assert.Equal(SameIdTwiceMessage, exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void AnAddedEntryWithAnIdThatIsMissingOrBlankIsRefused(string? entryId)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HelpRoute>(_ => entryId!)
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(
                Shown(model, new HomeRoute()), new HelpRoute(), RouteMetadata.Empty, ContextualChange.Push));

        Assert.Equal(BlankIdMessage, exception.Message);
    }

    // A parent that is not brought along is not asked for: a recipe whose parent the model does not map adds its
    // route all the same. One that is brought along must be mapped.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AParentThatComesAlongMustBeMapped(bool comesAlong)
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<PurchaseRoute>(
                _ => "purchase",
                recipe =>
                {
                    recipe.Under(_ => new SearchRoute());
                    if (comesAlong)
                        recipe.PushesWithParent();
                })
            .Build();
        NavigationState current = Shown(model, new HomeRoute());

        if (comesAlong)
        {
            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
                () => model.TryCreateContextualState(
                    current, new PurchaseRoute(), RouteMetadata.Empty, ContextualChange.Push));
            Assert.Equal(UnmappedParentMessage, exception.Message);
        }
        else
        {
            NavigationState? state = model.TryCreateContextualState(
                current, new PurchaseRoute(), RouteMetadata.Empty, ContextualChange.Push);
            Assert.Equal(["home", "purchase"], Ids(Stack(state!)));
        }
    }

    // At most 64 entries are made for a route: a level that brings 62 levels and home along is added, which makes
    // 64 entries over the one that was there, and a level that would bring one more is refused.
    [Fact]
    public void MoreThanSixtyFourAddedEntriesAreRefused()
    {
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<LevelRoute>(
                level => $"level:{level.Depth}",
                recipe => recipe
                    .Under(level => level.Depth > 1 ? new LevelRoute(level.Depth - 1) : new HomeRoute())
                    .PushesWithParent())
            .Map<HelpRoute>(_ => "help")
            .Build();
        NavigationState current = Shown(model, new HelpRoute());

        NavigationState? state = model.TryCreateContextualState(
            current, new LevelRoute(63), RouteMetadata.Empty, ContextualChange.Push);
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.TryCreateContextualState(
                current, new LevelRoute(64), RouteMetadata.Empty, ContextualChange.Push));

        Assert.Equal(65, Stack(state!).Entries.Count);
        Assert.Equal("help", Stack(state!).Entries[0].Id);
        Assert.Equal("home", Stack(state!).Entries[1].Id);
        Assert.Equal("level:63", Stack(state!).Top.Id);
        Assert.Equal(TooDeepMessage, exception.Message);
    }

    // The slot of an entry of the stack is asked for at most once in one change, however many entries are added,
    // and the slot of an entry that is added once.
    [Fact]
    public void TheSlotOfAnEntryIsAskedForAtMostOnceInOneChange()
    {
        var calls = new List<string>();
        var counting = false;
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home", recipe => recipe.Slot(_ => Slot("home")))
            .Map<GameRoute>(
                game => $"game:{game.GameId}",
                recipe => recipe.Under(_ => new HomeRoute()).Slot(game => Slot($"game:{game.GameId}")))
            .Map<ProductRoute>(
                product => $"product:{product.ProductId}",
                recipe => recipe.Under(_ => new GameRoute("a")).Slot(_ => Slot("product")).PushesWithParent())
            .Map<ReviewsRoute>(
                reviews => $"reviews:{reviews.ProductId}",
                recipe => recipe
                    .Under(reviews => new ProductRoute(reviews.ProductId))
                    .Slot(_ => Slot("reviews"))
                    .PushesWithParent())
            .Build();
        NavigationState current = Shown(model, new HomeRoute());
        foreach (string id in new[] { "x", "y" })
        {
            current = model.TryCreateContextualState(
                current, new GameRoute(id), RouteMetadata.Empty, ContextualChange.Push)!;
        }

        counting = true;
        NavigationState? state = model.TryCreateContextualState(
            current, new ReviewsRoute("1"), RouteMetadata.Empty, ContextualChange.Push);

        Assert.NotNull(state);
        Assert.Equal(["home", "game:x", "game:y", "game:a", "product:1", "reviews:1"], Ids(Stack(state)));
        Assert.Equal(
            ["game:a", "game:x", "game:y", "home", "product", "reviews"], calls.Order(StringComparer.Ordinal));

        string Slot(string slot)
        {
            if (counting)
                calls.Add(slot);

            return slot;
        }
    }

    // An exception from a scope or a slot function is not the model's: it comes out unchanged.
    [Theory]
    [InlineData("scope of the route")]
    [InlineData("scope of the root")]
    [InlineData("slot of the route")]
    [InlineData("slot of an entry")]
    public void AnExceptionFromAScopeOrASlotFunctionComesOutUnchanged(string from)
    {
        var thrown = new InvalidTimeZoneException("recipe");
        StackNavigationModel model = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(
                _ => "home",
                recipe => recipe
                    .Scope(_ => from == "scope of the root" ? throw thrown : null)
                    .Slot(_ => from == "slot of an entry" ? throw thrown : "other"))
            .Map<HelpRoute>(
                _ => "help",
                recipe => recipe
                    .Scope(_ => from == "scope of the route" ? throw thrown : null)
                    .Slot(_ => from == "slot of the route" ? throw thrown : "detail"))
            .Build();

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => model.TryCreateContextualState(
                Shown(model, new HomeRoute()), new HelpRoute(), RouteMetadata.Empty, ContextualChange.Push));

        Assert.Same(thrown, exception);
    }

    private static StackNode Stack(NavigationState state)
    {
        return (StackNode)state.ActiveWindow!.Root!;
    }

    private static IEnumerable<string> Ids(StackNode stack)
    {
        return stack.Entries.Select(entry => entry.Id);
    }

    // The canonical state of a route in the model's own window, from a state with no window.
    private static NavigationState Shown(StackNavigationModel model, AppRoute route)
    {
        return model.CreateCanonicalState(NavigationState.Empty, route, RouteMetadata.Empty, windowId: null);
    }

    // A window that shows something no model here made.
    private static WindowNode Other(string id)
    {
        return new WindowNode(id, new StackNode("x", [new RouteEntry($"{id}:search", new SearchRoute())]));
    }

    // A model that declares no scopes: home is a root, a game is shown over home, a mission over its game, and help
    // is a root.
    private static StackNavigationModel Games()
    {
        return new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<HelpRoute>(_ => "help")
            .Map<GameRoute>(game => $"game:{game.GameId}", recipe => recipe.Under(_ => new HomeRoute()))
            .Map<MissionRoute>(
                mission => $"game:{mission.GameId}:mission:{mission.MissionId}",
                recipe => recipe.Under(mission => new GameRoute(mission.GameId)))
            .Build();
    }

    // A model with scopes: a game is a root, and it and its missions have the game as their scope. Settings declares
    // no scope, about declares one whose function returns null, and help is added whatever the scope.
    private static StackNavigationModel ScopedGames()
    {
        return new StackNavigationModelBuilder("main", "main-stack")
            .Map<GameRoute>(game => $"game:{game.GameId}", recipe => recipe.Scope(game => game.GameId))
            .Map<MissionRoute>(
                mission => $"game:{mission.GameId}:mission:{mission.MissionId}",
                recipe => recipe.Under(mission => new GameRoute(mission.GameId)).Scope(mission => mission.GameId))
            .Map<SettingsRoute>(_ => "settings")
            .Map<AboutRoute>(_ => "about", recipe => recipe.Scope(_ => null))
            .Map<HelpRoute>(_ => "help", recipe => recipe.FromAnyScope())
            .Build();
    }

    // A model in which a purchase is shown over the slots screen, over the hub, and brings the slots screen along.
    private static StackNavigationModel Purchases()
    {
        return new StackNavigationModelBuilder("main", "main-stack")
            .Map<HubRoute>(_ => "hub")
            .Map<InboxRoute>(_ => "inbox", recipe => recipe.Under(_ => new HubRoute()))
            .Map<SlotsRoute>(_ => "slots", recipe => recipe.Under(_ => new HubRoute()))
            .Map<PurchaseRoute>(_ => "purchase", recipe => recipe.Under(_ => new SlotsRoute()).PushesWithParent())
            .Build();
    }

    // A model in which one product at a time is shown in detail: every product has the slot "detail". Reviews
    // declare no slot, and an offer has the slot it is made with, which can be none.
    private static StackNavigationModel Shop()
    {
        return new StackNavigationModelBuilder("main", "main-stack")
            .Map<CatalogRoute>(_ => "catalog")
            .Map<ProductRoute>(
                product => $"product:{product.ProductId}",
                recipe => recipe.Under(_ => new CatalogRoute()).Slot(_ => "detail"))
            .Map<ReviewsRoute>(reviews => $"reviews:{reviews.ProductId}")
            .Map<OfferRoute>(_ => "offer", recipe => recipe.Slot(offer => offer.Slot))
            .Build();
    }

    private sealed record HomeRoute : AppRoute;

    private sealed record HelpRoute : AppRoute;

    private sealed record SettingsRoute : AppRoute;

    private sealed record AboutRoute : AppRoute;

    private sealed record SearchRoute : AppRoute;

    private sealed record GameRoute(string GameId) : AppRoute;

    private sealed record MissionRoute(string GameId, string MissionId) : AppRoute;

    private sealed record HubRoute : AppRoute;

    private sealed record InboxRoute : AppRoute;

    private sealed record SlotsRoute : AppRoute;

    private sealed record PurchaseRoute : AppRoute;

    private sealed record CatalogRoute : AppRoute;

    private sealed record ProductRoute(string ProductId) : AppRoute;

    private sealed record ReviewsRoute(string ProductId) : AppRoute;

    private sealed record OfferRoute(string? Slot) : AppRoute;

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
}
