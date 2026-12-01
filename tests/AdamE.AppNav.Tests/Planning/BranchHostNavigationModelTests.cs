using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class BranchHostNavigationModelTests
{
    private const string Secret = "secret-7f3a";

    private const string TooDeepMessage =
        "A stack of more than 64 entries would be made for a route. Recipes must not name each other as parents " +
        "in a circle.";

    private const string BlankIdMessage =
        "The entry id function of a recipe returned an id that is null, empty or only white space.";

    private const string NoParentMessage =
        "The parent function of a recipe returned no route. A route with no parent is mapped without one.";

    private const string UnmappedParentMessage =
        "The parent function of a recipe returned a route that the model does not map. Every parent is mapped on " +
        "the builder.";

    private const string ParentOfAnotherBranchMessage =
        "The parent function of a recipe returned a route that is mapped to another branch. A route and the routes " +
        "it is shown under are mapped to one branch.";

    private const string NoRootMessage = "The root function of a branch returned no route. Every branch has a root.";

    private const string UnmappedRootMessage =
        "The root function of a branch returned a route that the model does not map. The root of a branch is " +
        "mapped to that branch on the builder.";

    private const string RootOfAnotherBranchMessage =
        "The root function of a branch returned a route that is mapped to another branch. The root of a branch is " +
        "mapped to that branch on the builder.";

    private const string RootWithAParentMessage =
        "The root function of a branch returned a route whose recipe names a parent. The root of a branch is shown " +
        "under no other route.";

    private const string NotTheRootMessage =
        "The stack of a route does not begin with the root of its branch. The route with no parent that a route is " +
        "shown under is the root its branch declares.";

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

    private const string NotMappedMessage =
        "This model does not map the route. A model is asked for a state only for a route it maps.";

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");

    [Fact]
    public void AModelMapsARouteByItsExactType()
    {
        INavigationModel model = Shop();

        Assert.True(model.Maps(new StoreRoute("a")));
        Assert.True(model.Maps(new ProductRoute("a", "1")));
        Assert.True(model.Maps(new ProductRoute("b", "2")));
        Assert.False(model.Maps(new HelpRoute()));
        Assert.False(model.Maps(new SpecialProductRoute("a", "1")));
        Assert.Equal("route", Assert.Throws<ArgumentNullException>(() => model.Maps(null!)).ParamName);
    }

    // The declared shape of a root is a host with the branches the model declares, in the order they were declared:
    // the branch of the route is selected and holds the route alone, and every other branch holds its root alone.
    // From a state with no window the model makes its own window, with the host as its root and no modals.
    [Fact]
    public void ARootIsShownInItsBranchWithEveryOtherBranchAtItsRoot()
    {
        BranchHostNavigationModel model = Shop();
        CartRoute route = new("a");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState state = model.CreateCanonicalState(NavigationState.Empty, route, metadata, windowId: null);

        WindowNode window = Assert.Single(state.Windows);
        Assert.Equal("main", window.Id);
        Assert.Equal("main", state.ActiveWindowId);
        Assert.Empty(window.Modals);
        var host = Assert.IsType<BranchHostNode>(window.Root);
        Assert.Equal("tabs", host.Id);
        Assert.Equal(["home", "catalog", "cart"], host.Branches.Select(branch => branch.Id));
        Assert.Equal(["home", "catalog", "cart"], host.Branches.Select(branch => branch.Content.Id));
        Assert.Equal("cart", host.SelectedBranchId);
        Assert.Equal("home", host.DefaultBranchId);
        Assert.Equal(new StoreRoute("a"), Assert.Single(Stack(host, "home").Entries).Route);
        Assert.Equal(new CatalogRoute("a"), Assert.Single(Stack(host, "catalog").Entries).Route);
        RouteEntry entry = Assert.Single(Stack(host, "cart").Entries);
        Assert.Equal("cart:a", entry.Id);
        Assert.Same(route, entry.Route);
        Assert.Same(metadata, entry.Metadata);
        Assert.Equal(["store:a"], Ids(host, "home"));
        Assert.Equal(["catalog:a"], Ids(host, "catalog"));
        Assert.Same(RouteMetadata.Empty, Stack(host, "home").Top.Metadata);
        Assert.Same(RouteMetadata.Empty, Stack(host, "catalog").Top.Metadata);
    }

    // The stack of a route with a parent is that of the parent with the route on top: the ancestors, the root first,
    // and the route last. The route's entry carries the metadata, and every other entry carries none.
    [Fact]
    public void ARouteIsShownOverItsAncestorsInItsBranchWithTheMetadataOnItsOwnEntry()
    {
        BranchHostNavigationModel model = Shop();
        ReviewRoute route = new("a", "1", "9");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState state = model.CreateCanonicalState(NavigationState.Empty, route, metadata, windowId: null);

        var host = (BranchHostNode)state.ActiveWindow!.Root!;
        StackNode stack = Stack(host, "catalog");
        Assert.Equal("catalog", host.SelectedBranchId);
        Assert.Equal(["catalog:a", "product:a:1", "review:a:1:9"], stack.Entries.Select(entry => entry.Id));
        Assert.Equal(new CatalogRoute("a"), stack.Entries[0].Route);
        Assert.Equal(new ProductRoute("a", "1"), stack.Entries[1].Route);
        Assert.Same(route, stack.Entries[2].Route);
        Assert.Same(RouteMetadata.Empty, stack.Entries[0].Metadata);
        Assert.Same(RouteMetadata.Empty, stack.Entries[1].Metadata);
        Assert.Same(metadata, stack.Entries[2].Metadata);
        Assert.Equal(["store:a"], Ids(host, "home"));
        Assert.Equal(["cart:a"], Ids(host, "cart"));
        Assert.Same(RouteMetadata.Empty, Stack(host, "home").Top.Metadata);
        Assert.Same(RouteMetadata.Empty, Stack(host, "cart").Top.Metadata);
    }

    // The default branch of the host is the one named on the builder, whichever branch is selected, and a model for
    // which none was named makes a host with none.
    [Fact]
    public void TheHostHasTheDefaultBranchThatWasNamedAndNoneWhereNoneWas()
    {
        BranchHostNavigationModel named = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("help", _ => new HelpRoute())
            .DefaultBranch("help")
            .Map<HomeRoute>("home", _ => "home")
            .Map<HelpRoute>("help", _ => "help")
            .Build();
        BranchHostNavigationModel unnamed = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Build();

        var withDefault = (BranchHostNode)named.CreateCanonicalState(
            NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: null).ActiveWindow!.Root!;
        var without = (BranchHostNode)unnamed.CreateCanonicalState(
            NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: null).ActiveWindow!.Root!;

        Assert.Equal("home", withDefault.SelectedBranchId);
        Assert.Equal("help", withDefault.DefaultBranchId);
        Assert.Null(without.DefaultBranchId);
    }

    // Every root function is given the route the model is asked to show, the same route, also the function of the
    // branch the route is mapped to, and the root a function returns is the route of the entry.
    [Fact]
    public void TheRootFunctionOfEveryBranchIsGivenTheRouteThatIsAskedFor()
    {
        var given = new List<(string Branch, AppRoute Route)>();
        HomeRoute home = new();
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", route => Record("home", route, home))
            .Branch("help", route => Record("help", route, new HelpRoute()))
            .Map<HomeRoute>("home", _ => "home")
            .Map<HelpRoute>("help", _ => "help")
            .Build();
        HelpRoute asked = new();

        NavigationState state = model.CreateCanonicalState(
            NavigationState.Empty, asked, RouteMetadata.Empty, windowId: null);

        Assert.Equal(2, given.Count);
        Assert.Contains(given, call => call.Branch == "home" && ReferenceEquals(call.Route, asked));
        Assert.Contains(given, call => call.Branch == "help" && ReferenceEquals(call.Route, asked));
        var host = (BranchHostNode)state.ActiveWindow!.Root!;
        Assert.Same(home, Stack(host, "home").Top.Route);
        Assert.Same(asked, Stack(host, "help").Top.Route);

        AppRoute Record(string branch, AppRoute route, AppRoute root)
        {
            given.Add((branch, route));
            return root;
        }
    }

    // The route the root functions are given is the one that is asked for also where it is shown over other routes:
    // it is not the route at the bottom of its stack.
    [Fact]
    public void TheRootFunctionsAreGivenARouteThatHasAncestorsItself()
    {
        var given = new List<AppRoute>();
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", route => Record(route, new HomeRoute()))
            .Branch("catalog", route => Record(route, new CatalogRoute("a")))
            .Map<HomeRoute>("home", _ => "home")
            .Map<CatalogRoute>("catalog", _ => "catalog")
            .Map<ProductRoute>("catalog", _ => "product", recipe => recipe.Under(_ => new CatalogRoute("a")))
            .Build();
        ProductRoute asked = new("a", "1");

        model.CreateCanonicalState(NavigationState.Empty, asked, RouteMetadata.Empty, windowId: null);

        Assert.Equal(2, given.Count);
        Assert.All(given, route => Assert.Same(asked, route));

        AppRoute Record(AppRoute route, AppRoute root)
        {
            given.Add(route);
            return root;
        }
    }

    // With no window named, the route is shown in the active window, which need not be the first, and the other
    // windows are kept, the same windows.
    [Fact]
    public void WithNoWindowNamedTheRouteIsShownInTheActiveWindow()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = TwoWindows().WithActiveWindow("second");

        NavigationState state = model.CreateCanonicalState(
            current, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: null);

        Assert.Equal(["main", "second"], state.Windows.Select(window => window.Id));
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal("second", state.ActiveWindowId);
        Assert.Equal(["catalog:a", "product:a:1"], Ids((BranchHostNode)state.ActiveWindow!.Root!, "catalog"));
    }

    // The window the request names is the one the route is shown in, whether or not it is the active one, and it is
    // the active window of the state returned.
    [Fact]
    public void AWindowThatIsNamedIsTheOneThatChangesAndBecomesActive()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = TwoWindows();

        NavigationState state = model.CreateCanonicalState(
            current, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: "second");

        Assert.Equal("main", current.ActiveWindowId);
        Assert.Equal("second", state.ActiveWindowId);
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal(["catalog:a", "product:a:1"], Ids((BranchHostNode)state.Windows[1].Root!, "catalog"));
    }

    // A window id that names no window of the state adds a window under that id, after the others. With no window in
    // the state, the window named is the only one.
    [Fact]
    public void AWindowIdThatNamesNoWindowAddsOneAfterTheOthers()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = TwoWindows();

        NavigationState added = model.CreateCanonicalState(
            current, new StoreRoute("a"), RouteMetadata.Empty, windowId: "third");
        NavigationState only = model.CreateCanonicalState(
            NavigationState.Empty, new StoreRoute("a"), RouteMetadata.Empty, windowId: "third");

        Assert.Equal(["main", "second", "third"], added.Windows.Select(window => window.Id));
        Assert.Same(current.Windows[0], added.Windows[0]);
        Assert.Same(current.Windows[1], added.Windows[1]);
        Assert.Equal("third", added.ActiveWindowId);
        Assert.Equal("tabs", added.ActiveWindow!.Root!.Id);
        Assert.Equal("third", Assert.Single(only.Windows).Id);
    }

    // A window id that differs only in case names another window.
    [Fact]
    public void AWindowWhoseIdDiffersOnlyInCaseIsAnotherWindow()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = TwoWindows();

        NavigationState state = model.CreateCanonicalState(
            current, new StoreRoute("a"), RouteMetadata.Empty, windowId: "MAIN");

        Assert.Equal(["main", "second", "MAIN"], state.Windows.Select(window => window.Id));
        Assert.Equal("MAIN", state.ActiveWindowId);
    }

    // Whatever the window showed is gone: a root of another kind and its modals, and, where the window showed a host
    // of the model, what its branches held and which of them was selected.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDeclaredShapeReplacesWhateverTheWindowShowed(bool aHostOfTheModel)
    {
        BranchHostNavigationModel model = Shop();
        NavigationState shown = model.CreateCanonicalState(
            NavigationState.Empty, new ReviewRoute("a", "1", "9"), RouteMetadata.Empty, windowId: null);
        WindowNode window = aHostOfTheModel
            ? shown.ActiveWindow!
            : new WindowNode("main", new StackNode("stack", [new RouteEntry("help-1", new HelpRoute())]));
        var current = new NavigationState(
            [window.PushModal(new ModalNode("help-modal", new RouteEntry("help-2", new HelpRoute())))]);

        NavigationState state = model.CreateCanonicalState(
            current, new CartRoute("a"), RouteMetadata.Empty, windowId: null);

        WindowNode changed = Assert.Single(state.Windows);
        Assert.Empty(changed.Modals);
        var host = Assert.IsType<BranchHostNode>(changed.Root);
        Assert.Equal("cart", host.SelectedBranchId);
        Assert.Equal(["store:a"], Ids(host, "home"));
        Assert.Equal(["catalog:a"], Ids(host, "catalog"));
        Assert.Equal(["cart:a"], Ids(host, "cart"));
        Assert.Single(current.ActiveWindow!.Modals);
    }

    // The state depends on nothing of the current state but its windows and which is active, so equal arguments give
    // equal states, and the canonical state of a state that already is canonical equals it.
    [Fact]
    public void EqualArgumentsGiveEqualStates()
    {
        BranchHostNavigationModel model = Shop();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState first = model.CreateCanonicalState(
            NavigationState.Empty, new ProductRoute("a", "1"), metadata, windowId: null);
        NavigationState second = model.CreateCanonicalState(
            NavigationState.Empty, new ProductRoute("a", "1"), metadata, windowId: null);
        NavigationState again = model.CreateCanonicalState(first, new ProductRoute("a", "1"), metadata, windowId: null);

        Assert.Equal(first, second);
        Assert.Equal(first, again);
    }

    // An entry the window showed under the same id, for an equal route, is the same occurrence, in whichever branch
    // it is made. It is put in again with the metadata the declared shape gives it: the route's own entry the
    // metadata given, and every other entry none.
    [Fact]
    public void AnEntryTheWindowShowedForAnEqualRouteIsPutInAgainWithTheMetadataOfTheDeclaredShape()
    {
        BranchHostNavigationModel model = Shop();
        RouteMetadata old = RouteMetadata.Empty.With(Campaign, "winter");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "stack",
                    [
                        new RouteEntry("store:a", new StoreRoute("a"), old),
                        new RouteEntry("catalog:a", new CatalogRoute("a"), old),
                        new RouteEntry("product:a:1", new ProductRoute("a", "1"), old),
                    ])),
        ]);

        NavigationState state = model.CreateCanonicalState(
            current, new ProductRoute("a", "1"), metadata, windowId: null);

        var host = (BranchHostNode)state.ActiveWindow!.Root!;
        Assert.Same(RouteMetadata.Empty, Stack(host, "home").Top.Metadata);
        Assert.Same(RouteMetadata.Empty, Stack(host, "catalog").Entries[0].Metadata);
        Assert.Same(metadata, Stack(host, "catalog").Entries[1].Metadata);
    }

    // An id says which occurrence of a route an entry is, so the model refuses to give an entry the id that the
    // window uses for a route that is not equal, whichever of the entries it makes that is: the route's, an
    // ancestor's, or the root of another branch. Where in the window the entry that is there is, makes no difference.
    [Theory]
    [InlineData("product:a:1", false)]
    [InlineData("catalog:a", false)]
    [InlineData("store:a", false)]
    [InlineData("cart:a", false)]
    [InlineData("product:a:1", true)]
    [InlineData("cart:a", true)]
    public void AnIdTheWindowUsesForAnotherRouteIsRefused(string id, bool inAModal)
    {
        BranchHostNavigationModel model = Shop();
        RouteEntry taken = new(id, new ProductRoute(Secret, "0"));
        WindowNode window = inAModal
            ? new WindowNode(
                "main",
                new StackNode("stack", [new RouteEntry("help", new HelpRoute())]),
                [new ModalNode("modal", new RouteEntry("help-2", new HelpRoute()), new StackNode("m", [taken]))])
            : new WindowNode("main", new StackNode("stack", [taken]));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                new NavigationState([window]), new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(OtherRouteMessage, exception.Message);
    }

    // An id is used once in the whole state, so an id that an entry of another window has is refused, also where
    // that entry shows an equal route, and whichever of the entries the model makes has it.
    [Theory]
    [InlineData("product:a:1", null)]
    [InlineData("store:a", null)]
    [InlineData("cart:a", "second")]
    [InlineData("catalog:a", "third")]
    public void AnIdThatAnEntryOfAnotherWindowHasIsRefused(string id, string? windowId)
    {
        BranchHostNavigationModel model = Shop();
        AppRoute equal = id switch
        {
            "product:a:1" => new ProductRoute("a", "1"),
            "store:a" => new StoreRoute("a"),
            "cart:a" => new CartRoute("a"),
            _ => new CatalogRoute("a"),
        };
        NavigationState current = new NavigationState(
        [
            new WindowNode("main", new StackNode("stack", [new RouteEntry(id, equal)])),
            new WindowNode("second", new StackNode("stack", [new RouteEntry("other", new HelpRoute())])),
        ]).WithActiveWindow("second");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(current, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId));

        Assert.Equal(OtherWindowMessage, exception.Message);
    }

    // An id that an entry of another window has is refused whatever route that entry shows: its route is not asked
    // whether it is equal.
    [Fact]
    public void TheRouteOfAnEntryOfAnotherWindowIsNotAsked()
    {
        BranchHostNavigationModel model = Shop();
        AskedRoute other = new();
        NavigationState current = new NavigationState(
        [
            new WindowNode("main", new StackNode("stack", [new RouteEntry("store:a", other)])),
            new WindowNode("second", new StackNode("stack", [new RouteEntry("help", new HelpRoute())])),
        ]).WithActiveWindow("second");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(current, new StoreRoute("a"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(OtherWindowMessage, exception.Message);
        Assert.Equal(0, other.TimesAsked);
    }

    // Each window of a model has every branch, so with ids made from the route alone a second window is refused as
    // soon as one of its roots is equal to a root of the first, also where another route is asked for. A window whose
    // roots all differ is made.
    [Fact]
    public void ASecondWindowWithAnEqualRootIsRefusedWhereIdsAreMadeFromTheRouteAlone()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState one = model.CreateCanonicalState(
            NavigationState.Empty, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: null);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(one, new CartRoute("a"), RouteMetadata.Empty, windowId: "second"));
        NavigationState two = model.CreateCanonicalState(
            one, new CartRoute("b"), RouteMetadata.Empty, windowId: "second");

        Assert.Equal(OtherWindowMessage, exception.Message);
        Assert.Equal(["main", "second"], two.Windows.Select(window => window.Id));
        Assert.Equal(["store:b"], Ids((BranchHostNode)two.Windows[1].Root!, "home"));
    }

    // Ids are compared ordinally and case-sensitively, as a state compares them: an id that differs only in case is
    // another id.
    [Fact]
    public void IdsThatDifferOnlyInCaseAreDifferentIds()
    {
        BranchHostNavigationModel model = Shop();
        var current = new NavigationState(
        [
            new WindowNode("main", new StackNode("stack", [new RouteEntry("STORE:A", new HelpRoute())])),
            new WindowNode("second", new StackNode("stack", [new RouteEntry("CART:A", new HelpRoute())])),
        ]);

        NavigationState state = model.CreateCanonicalState(
            current, new StoreRoute("a"), RouteMetadata.Empty, windowId: null);

        Assert.Equal(["store:a"], Ids((BranchHostNode)state.ActiveWindow!.Root!, "home"));
    }

    // A function that takes the id of the window can give the entries of each window ids of their own, so that two
    // windows show the same route. It is given the id of the window the route is shown in, for the route, for each
    // of its ancestors and for the root of every other branch.
    [Fact]
    public void AnEntryIdFunctionThatTakesTheWindowIdLetsTwoWindowsShowTheSameRoute()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("catalog", route => new CatalogRoute(((StoreScopedRoute)route).StoreId))
            .Map<HomeRoute>("home", (_, windowId) => $"{windowId}/home")
            .Map<CatalogRoute>("catalog", (catalog, windowId) => $"{windowId}/catalog:{catalog.StoreId}")
            .Map<ProductRoute>(
                "catalog",
                (product, windowId) => $"{windowId}/product:{product.ProductId}",
                recipe => recipe.Under(product => new CatalogRoute(product.StoreId)))
            .Build();

        NavigationState one = model.CreateCanonicalState(
            NavigationState.Empty, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: null);
        NavigationState two = model.CreateCanonicalState(
            one, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: "second");

        var first = (BranchHostNode)two.Windows[0].Root!;
        var second = (BranchHostNode)two.Windows[1].Root!;
        Assert.Equal(["main/home"], Ids(first, "home"));
        Assert.Equal(["main/catalog:a", "main/product:1"], Ids(first, "catalog"));
        Assert.Equal(["second/home"], Ids(second, "home"));
        Assert.Equal(["second/catalog:a", "second/product:1"], Ids(second, "catalog"));
    }

    // Two of the entries the model makes for one state cannot be the same occurrence: an id that two entries of the
    // route's stack share is refused, and so is one that the root of another branch shares with one of them, or with
    // the root of a third branch, whichever two they are.
    [Theory]
    [InlineData("same", "help", "same", "product")]
    [InlineData("home", "help", "same", "same")]
    [InlineData("same", "help", "catalog", "same")]
    [InlineData("home", "same", "same", "product")]
    [InlineData("home", "same", "catalog", "same")]
    [InlineData("same", "same", "catalog", "product")]
    public void TwoEntriesOfADeclaredShapeWithTheSameIdAreRefused(
        string home, string help, string catalog, string product)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("catalog", route => new CatalogRoute(((StoreScopedRoute)route).StoreId))
            .Branch("help", _ => new HelpRoute())
            .Map<HomeRoute>("home", _ => home)
            .Map<HelpRoute>("help", _ => help)
            .Map<CatalogRoute>("catalog", _ => catalog)
            .Map<ProductRoute>(
                "catalog", _ => product, recipe => recipe.Under(route => new CatalogRoute(route.StoreId)))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(SameIdTwiceMessage, exception.Message);
    }

    // An entry id that is null, empty or only white space is refused, for the route, for an ancestor and for the root
    // of another branch.
    [Theory]
    [InlineData(null, "route")]
    [InlineData("", "route")]
    [InlineData(" ", "route")]
    [InlineData(null, "ancestor")]
    [InlineData("\t", "ancestor")]
    [InlineData(null, "root")]
    [InlineData("", "root")]
    public void AnEntryIdThatIsMissingOrBlankIsRefused(string? entryId, string of)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("catalog", route => new CatalogRoute(((StoreScopedRoute)route).StoreId))
            .Map<HomeRoute>("home", _ => of == "root" ? entryId! : "home")
            .Map<CatalogRoute>("catalog", _ => of == "ancestor" ? entryId! : "catalog")
            .Map<ProductRoute>(
                "catalog",
                _ => of == "route" ? entryId! : "product",
                recipe => recipe.Under(product => new CatalogRoute(product.StoreId)))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(BlankIdMessage, exception.Message);
    }

    [Fact]
    public void AParentFunctionThatReturnsNoRouteIsRefused()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<HelpRoute>("home", _ => "help", recipe => recipe.Under(_ => null!))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new HelpRoute(), RouteMetadata.Empty, windowId: null));

        Assert.Equal(NoParentMessage, exception.Message);
    }

    // A parent is mapped by its exact type, as every route is: a parent of a type derived from a mapped type is not
    // mapped by that.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AParentThatTheModelDoesNotMapIsRefused(bool derived)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("catalog", _ => new CatalogRoute("a"))
            .Map<CatalogRoute>("catalog", _ => "catalog")
            .Map<ProductRoute>("catalog", _ => "product", recipe => recipe.Under(_ => new CatalogRoute("a")))
            .Map<ReviewRoute>(
                "catalog",
                _ => "review",
                recipe => recipe.Under(_ => derived ? new SpecialProductRoute(Secret, "1") : new HelpRoute()))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new ReviewRoute("a", "1", "9"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(UnmappedParentMessage, exception.Message);
    }

    // A route and the routes it is shown under are in one branch: a parent that is mapped to another branch is
    // refused, the parent of the route as well as the parent of an ancestor.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AParentThatIsMappedToAnotherBranchIsRefused(bool ofAnAncestor)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("catalog", _ => new CatalogRoute("a"))
            .Map<HomeRoute>("home", _ => "home")
            .Map<CatalogRoute>("catalog", _ => "catalog")
            .Map<ProductRoute>(
                "catalog",
                _ => "product",
                recipe => recipe.Under(_ => ofAnAncestor ? new HomeRoute() : new CatalogRoute("a")))
            .Map<ReviewRoute>(
                "catalog",
                _ => "review",
                recipe => recipe.Under(_ => ofAnAncestor ? new ProductRoute("a", "1") : new HomeRoute()))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new ReviewRoute("a", "1", "9"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(ParentOfAnotherBranchMessage, exception.Message);
    }

    // A stack of 64 entries is made, and one of 65 is refused.
    [Fact]
    public void AStackOfMoreThanSixtyFourEntriesIsRefused()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<LevelRoute>(
                "home",
                level => $"level:{level.Depth}",
                recipe => recipe.Under(level => level.Depth > 1 ? new LevelRoute(level.Depth - 1) : new HomeRoute()))
            .Build();

        NavigationState deepest = model.CreateCanonicalState(
            NavigationState.Empty, new LevelRoute(63), RouteMetadata.Empty, windowId: null);
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new LevelRoute(64), RouteMetadata.Empty, windowId: null));

        Assert.Equal(64, Stack((BranchHostNode)deepest.ActiveWindow!.Root!, "home").Entries.Count);
        Assert.Equal(TooDeepMessage, exception.Message);
    }

    [Fact]
    public void RecipesThatNameEachOtherInACircleAreRefused()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home", recipe => recipe.Under(_ => new HelpRoute()))
            .Map<HelpRoute>("home", _ => "help", recipe => recipe.Under(_ => new HomeRoute()))
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new HomeRoute(), RouteMetadata.Empty, windowId: null));

        Assert.Equal(TooDeepMessage, exception.Message);
    }

    // The root a root function returns is a route that is mapped to its branch with no parent. Each mistake is
    // refused for the branch the route is shown in and for another branch.
    [Theory]
    [InlineData("none", false, NoRootMessage)]
    [InlineData("none", true, NoRootMessage)]
    [InlineData("unmapped", false, UnmappedRootMessage)]
    [InlineData("unmapped", true, UnmappedRootMessage)]
    [InlineData("derived", false, UnmappedRootMessage)]
    [InlineData("another branch", false, RootOfAnotherBranchMessage)]
    [InlineData("another branch", true, RootOfAnotherBranchMessage)]
    [InlineData("with a parent", false, RootWithAParentMessage)]
    [InlineData("with a parent", true, RootWithAParentMessage)]
    public void ARootThatIsNotARootOfItsBranchIsRefused(string mistake, bool ofTheRoutesBranch, string message)
    {
        AppRoute Wrong(AppRoute ofAnotherBranch) => mistake switch
        {
            "none" => null!,
            "unmapped" => new HelpRoute(),
            "derived" => new SpecialProductRoute(Secret, "1"),
            "another branch" => ofAnotherBranch,
            _ => new ProductRoute(Secret, "1"),
        };

        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => ofTheRoutesBranch ? new HomeRoute() : Wrong(new CatalogRoute("a")))
            .Branch("catalog", _ => ofTheRoutesBranch ? Wrong(new HomeRoute()) : new CatalogRoute("a"))
            .Map<HomeRoute>("home", _ => "home")
            .Map<ProductRoute>(
                mistake == "with a parent" && !ofTheRoutesBranch ? "home" : "catalog",
                _ => "product",
                recipe => recipe.Under(_ => mistake == "with a parent" && !ofTheRoutesBranch
                    ? new HomeRoute()
                    : new CatalogRoute("a")))
            .Map<CatalogRoute>("catalog", _ => "catalog")
            .Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new CatalogRoute("a"), RouteMetadata.Empty, windowId: null));

        Assert.Equal(message, exception.Message);
    }

    // The stack of a route begins with the root of its branch: a route with no parent that is not the root its branch
    // declares is refused, whether it is of another type or of the same type and not equal, and so is a route that is
    // shown under one.
    [Theory]
    [InlineData("another type")]
    [InlineData("not equal")]
    [InlineData("under one that is not equal")]
    public void AStackThatDoesNotBeginWithTheRootOfItsBranchIsRefused(string which)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("catalog", _ => new CatalogRoute("a"))
            .Map<CatalogRoute>("catalog", catalog => $"catalog:{catalog.StoreId}")
            .Map<CartRoute>("catalog", _ => "cart")
            .Map<ProductRoute>(
                "catalog", _ => "product", recipe => recipe.Under(product => new CatalogRoute(product.StoreId)))
            .Build();
        AppRoute route = which switch
        {
            "another type" => new CartRoute("a"),
            "not equal" => new CatalogRoute(Secret),
            _ => new ProductRoute(Secret, "1"),
        };

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => model.CreateCanonicalState(NavigationState.Empty, route, RouteMetadata.Empty, windowId: null));

        Assert.Equal(NotTheRootMessage, exception.Message);
    }

    // Whether the stack begins with the root of its branch is asked of the route at the bottom of the stack, given
    // the root the function returned, once. The route at the bottom of the stack is the one that is shown.
    [Fact]
    public void TheRouteAtTheBottomOfTheStackIsAskedWhetherItIsTheRootOfItsBranch()
    {
        AskedRoute returned = new();
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("only", _ => returned)
            .Map<AskedRoute>("only", _ => "asked")
            .Build();
        AskedRoute asked = new();

        NavigationState state = model.CreateCanonicalState(
            NavigationState.Empty, asked, RouteMetadata.Empty, windowId: null);

        Assert.Equal(1, asked.TimesAsked);
        Assert.Equal(0, returned.TimesAsked);
        Assert.Same(asked, Stack((BranchHostNode)state.ActiveWindow!.Root!, "only").Top.Route);
    }

    // An exception from a function of the model is not the model's: it comes out unchanged.
    [Theory]
    [InlineData("entry id")]
    [InlineData("parent")]
    [InlineData("root")]
    [InlineData("root of another branch")]
    public void AnExceptionFromAFunctionOfTheModelComesOutUnchanged(string from)
    {
        var thrown = new InvalidTimeZoneException("function");
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => from == "root of another branch" ? throw thrown : new HomeRoute())
            .Branch("catalog", _ => from == "root" ? throw thrown : new CatalogRoute("a"))
            .Map<HomeRoute>("home", _ => "home")
            .Map<CatalogRoute>("catalog", _ => "catalog")
            .Map<ProductRoute>(
                "catalog",
                _ => from == "entry id" ? throw thrown : "product",
                recipe => recipe.Under(_ => from == "parent" ? throw thrown : new CatalogRoute("a")))
            .Build();

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => model.CreateCanonicalState(
                NavigationState.Empty, new ProductRoute("a", "1"), RouteMetadata.Empty, windowId: null));

        Assert.Same(thrown, exception);
    }

    // Routes are compared with the Equals of the app's route, where the window has an entry under one of the new ids
    // and where the bottom of a stack is compared with the root of its branch, and an exception it throws comes out
    // unchanged.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExceptionFromTheEqualsOfARouteComesOutUnchanged(bool comparedWithTheRoot)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("only", _ => new ThrowingRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<ThrowingRoute>("only", _ => "throwing")
            .Build();
        NavigationState current = comparedWithTheRoot
            ? NavigationState.Empty
            : new NavigationState(
                [new WindowNode("main", new StackNode("stack", [new RouteEntry("home", new ThrowingRoute())]))]);
        AppRoute route = comparedWithTheRoot ? new ThrowingRoute() : new HomeRoute();

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => model.CreateCanonicalState(current, route, RouteMetadata.Empty, windowId: null));

        Assert.Same(ThrowingRoute.Thrown, exception);
    }

    // Whether two routes are equal is asked of the route of the entry that is there, given the route of the entry
    // that is made, once.
    [Fact]
    public void TheRouteOfTheEntryThatIsThereIsAskedWhetherTheRoutesAreEqual()
    {
        AskedRoute made = new();
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("asked", _ => made)
            .Map<HomeRoute>("home", _ => "home")
            .Map<AskedRoute>("asked", _ => "asked")
            .Build();
        AskedRoute there = new();
        var current = new NavigationState(
            [new WindowNode("main", new StackNode("stack", [new RouteEntry("asked", there)]))]);

        NavigationState state = model.CreateCanonicalState(
            current, new HomeRoute(), RouteMetadata.Empty, windowId: null);

        Assert.Equal(1, there.TimesAsked);
        Assert.Equal(0, made.TimesAsked);
        Assert.Same(made, Stack((BranchHostNode)state.ActiveWindow!.Root!, "asked").Top.Route);
    }

    [Fact]
    public void TheArgumentsOfTheCanonicalStateAreCheckedInOrder()
    {
        BranchHostNavigationModel model = Shop();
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
            () => model.CreateCanonicalState(state, new StoreRoute("a"), none, string.Empty));
        ArgumentException route = Assert.Throws<ArgumentException>(
            () => model.CreateCanonicalState(state, new HelpRoute(), none, "main"));
        ArgumentException derived = Assert.Throws<ArgumentException>(
            () => model.CreateCanonicalState(state, new SpecialProductRoute("a", "1"), none, "main"));

        Assert.Equal("windowId", window.ParamName);
        Assert.Equal("windowId", empty.ParamName);
        Assert.Equal("route", route.ParamName);
        Assert.StartsWith(NotMappedMessage, route.Message, StringComparison.Ordinal);
        Assert.Equal("route", derived.ParamName);
    }

    // Contextual changes are not built yet: the model declines every one, for a state it made as for any other, once
    // it has checked its arguments.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void TheModelDeclinesEveryContextualChange(ContextualChange change)
    {
        BranchHostNavigationModel model = Shop();
        NavigationState shown = model.CreateCanonicalState(
            NavigationState.Empty, new CatalogRoute("a"), RouteMetadata.Empty, windowId: null);

        Assert.Null(model.TryCreateContextualState(shown, new ProductRoute("a", "1"), RouteMetadata.Empty, change));
        Assert.Null(
            model.TryCreateContextualState(
                NavigationState.Empty, new ProductRoute("a", "1"), RouteMetadata.Empty, change));
    }

    [Fact]
    public void TheArgumentsOfAContextualChangeAreCheckedInOrder()
    {
        BranchHostNavigationModel model = Shop();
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

    // A model for a shop with three tabs. The root of each tab is of the store of the route that is asked for. A
    // product is shown over the catalog of its store, and a review over its product.
    private static BranchHostNavigationModel Shop()
    {
        return new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", route => new StoreRoute(((StoreScopedRoute)route).StoreId))
            .Branch("catalog", route => new CatalogRoute(((StoreScopedRoute)route).StoreId))
            .Branch("cart", route => new CartRoute(((StoreScopedRoute)route).StoreId))
            .DefaultBranch("home")
            .Map<StoreRoute>("home", store => $"store:{store.StoreId}")
            .Map<CatalogRoute>("catalog", catalog => $"catalog:{catalog.StoreId}")
            .Map<ProductRoute>(
                "catalog",
                product => $"product:{product.StoreId}:{product.ProductId}",
                recipe => recipe.Under(product => new CatalogRoute(product.StoreId)))
            .Map<ReviewRoute>(
                "catalog",
                review => $"review:{review.StoreId}:{review.ProductId}:{review.ReviewId}",
                recipe => recipe.Under(review => new ProductRoute(review.StoreId, review.ProductId)))
            .Map<CartRoute>("cart", cart => $"cart:{cart.StoreId}")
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

    private static StackNode Stack(BranchHostNode host, string branchId)
    {
        return (StackNode)host.Branches.Single(branch => branch.Id == branchId).Content;
    }

    private static IEnumerable<string> Ids(BranchHostNode host, string branchId)
    {
        return Stack(host, branchId).Entries.Select(entry => entry.Id);
    }

    private abstract record StoreScopedRoute(string StoreId) : AppRoute;

    private sealed record StoreRoute(string StoreId) : StoreScopedRoute(StoreId);

    private sealed record CatalogRoute(string StoreId) : StoreScopedRoute(StoreId);

    private sealed record CartRoute(string StoreId) : StoreScopedRoute(StoreId);

    private record ProductRoute(string StoreId, string ProductId) : StoreScopedRoute(StoreId);

    private sealed record SpecialProductRoute(string StoreId, string ProductId) : ProductRoute(StoreId, ProductId);

    private sealed record ReviewRoute(string StoreId, string ProductId, string ReviewId) : StoreScopedRoute(StoreId);

    private sealed record HomeRoute : AppRoute;

    private sealed record HelpRoute : AppRoute;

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
