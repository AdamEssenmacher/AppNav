using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class BranchHostNavigationModelContextualTests
{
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

    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteMetadata Spring = RouteMetadata.Empty.With(Campaign, "spring");

    // A push adds the route on top of the stack of its branch, in the active window. The entries that were there
    // are carried over, the same entries, the new entry carries the metadata, and the other branches and the other
    // windows are kept, the same ones. The host keeps its id and its default branch.
    [Fact]
    public void APushAddsTheRouteOnTopOfTheStackOfItsBranch()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Shown(model, new CatalogRoute("a")).AddWindow(Other("second"));
        ProductRoute route = new("a", "1");

        NavigationState? state = model.TryCreateContextualState(current, route, Spring, ContextualChange.Push);

        Assert.NotNull(state);
        Assert.Equal("main", state.ActiveWindowId);
        Assert.Same(current.Windows[1], state.Windows[1]);
        BranchHostNode before = Host(current);
        BranchHostNode after = Host(state);
        Assert.Equal("tabs", after.Id);
        Assert.Equal("home", after.DefaultBranchId);
        Assert.Equal("catalog", after.SelectedBranchId);
        Assert.Equal(["home", "catalog", "cart"], after.Branches.Select(branch => branch.Id));
        Assert.Same(before.Branches[0], after.Branches[0]);
        Assert.Same(before.Branches[2], after.Branches[2]);
        StackNode stack = Stack(after, "catalog");
        Assert.Equal("catalog", stack.Id);
        Assert.Equal(["catalog:a", "product:a:1"], Ids(after, "catalog"));
        Assert.Same(Stack(before, "catalog").Entries[0], stack.Entries[0]);
        Assert.Same(route, stack.Top.Route);
        Assert.Same(Spring, stack.Top.Metadata);
        Assert.Equal(["catalog:a"], Ids(before, "catalog"));
    }

    // The change is made where the app is, which is the active window, whichever of the windows that is.
    [Fact]
    public void AChangeIsMadeInTheActiveWindowWhicheverItIs()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState shown = Shown(model, new CatalogRoute("a"));
        NavigationState current = new NavigationState(
            [Other("first"), new WindowNode("second", shown.ActiveWindow!.Root)]).WithActiveWindow("second");

        NavigationState? state = Push(model, current, new ProductRoute("a", "1"));

        Assert.NotNull(state);
        Assert.Equal("second", state.ActiveWindowId);
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal(["catalog:a", "product:a:1"], Ids(Host(state), "catalog"));
    }

    // A route is added to the branch it is mapped to, whichever branch is selected, and that branch becomes the
    // selected one. For a push the branch that was selected is kept as it is, the same branch.
    [Fact]
    public void APushForARouteOfAnotherBranchIsMadeInItsBranchWhichBecomesTheSelectedOne()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Push(model, Shown(model, new CatalogRoute("a")), new ProductRoute("a", "1"))!;

        NavigationState? state = Push(model, current, new CheckoutRoute("a"));

        Assert.NotNull(state);
        BranchHostNode after = Host(state);
        Assert.Equal("cart", after.SelectedBranchId);
        Assert.Equal("home", after.DefaultBranchId);
        Assert.Equal(["cart:a", "checkout:a"], Ids(after, "cart"));
        Assert.Same(Host(current).Branches[1], after.Branches[1]);
        Assert.Same(Host(current).Branches[0], after.Branches[0]);
        Assert.Equal("catalog", Host(current).SelectedBranchId);
    }

    // A replacement in the selected branch takes the top entry off first and then adds the route.
    [Fact]
    public void AReplaceInTheSelectedBranchPutsTheRouteInPlaceOfTheTop()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Push(model, Shown(model, new CartRoute("a")), new CheckoutRoute("a"))!;
        CouponRoute route = new("a");

        NavigationState? state = model.TryCreateContextualState(current, route, Spring, ContextualChange.ReplaceTop);

        Assert.NotNull(state);
        StackNode stack = Stack(Host(state), "cart");
        Assert.Equal(["cart:a", "coupon:a"], stack.Entries.Select(entry => entry.Id));
        Assert.Same(Stack(Host(current), "cart").Entries[0], stack.Entries[0]);
        Assert.Same(Spring, stack.Top.Metadata);
        Assert.Equal("cart", Host(state).SelectedBranchId);
    }

    // The root of a branch stays: a replacement where the top is the root adds the route over it.
    [Fact]
    public void AReplaceDoesNotTakeOffTheRootOfTheBranch()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Shown(model, new CartRoute("a"));

        NavigationState? state = Replace(model, current, new CheckoutRoute("a"));

        Assert.NotNull(state);
        Assert.Equal(["cart:a", "checkout:a"], Ids(Host(state), "cart"));
        Assert.Same(Stack(Host(current), "cart").Entries[0], Stack(Host(state), "cart").Entries[0]);
    }

    // A replacement for a route of another branch takes the top off the stack of the branch that was selected,
    // unless that is its root, and adds the route to its own branch as a push does: the top of that stack stays.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReplaceFromAnotherBranchTakesOffTheTopThereAndPushesInItsOwnBranch(bool theSelectedIsAtItsRoot)
    {
        BranchHostNavigationModel model = Shop();
        NavigationState cart = Push(model, Shown(model, new CartRoute("a")), new CheckoutRoute("a"))!;
        NavigationState current = Push(model, cart, new CatalogRoute("a"))!;
        if (!theSelectedIsAtItsRoot)
            current = Push(model, Push(model, current, new ProductRoute("a", "1"))!, new ReviewRoute("a", "1", "9"))!;

        NavigationState? state = Replace(model, current, new CouponRoute("a"));

        Assert.NotNull(state);
        BranchHostNode after = Host(state);
        Assert.Equal("cart", after.SelectedBranchId);
        Assert.Equal(["cart:a", "checkout:a", "coupon:a"], Ids(after, "cart"));
        if (theSelectedIsAtItsRoot)
        {
            Assert.Same(Host(current).Branches[1], after.Branches[1]);
        }
        else
        {
            Assert.Equal(["catalog:a", "product:a:1"], Ids(after, "catalog"));
            Assert.Same(Stack(Host(current), "catalog").Entries[1], Stack(after, "catalog").Entries[1]);
        }

        Assert.Equal("catalog", Host(current).SelectedBranchId);
    }

    // A route with no parent is the root of its branch: asked for, it leaves the root alone in the stack of its
    // branch, under the id it had and with the metadata given, whichever change is asked for.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void TheRootOfABranchIsShownAloneInItsBranch(ContextualChange change)
    {
        BranchHostNavigationModel model = Shop();
        NavigationState product = Push(model, Shown(model, new CatalogRoute("a")), new ProductRoute("a", "1"))!;
        NavigationState current = Push(model, product, new CouponRoute("a"))!;
        CatalogRoute route = new("a");

        NavigationState? state = model.TryCreateContextualState(current, route, Spring, change);

        Assert.NotNull(state);
        BranchHostNode after = Host(state);
        Assert.Equal("catalog", after.SelectedBranchId);
        RouteEntry root = Assert.Single(Stack(after, "catalog").Entries);
        Assert.Equal("catalog:a", root.Id);
        Assert.Same(route, root.Route);
        Assert.Same(Spring, root.Metadata);
        Assert.Equal(
            change is ContextualChange.ReplaceTop ? ["cart:a"] : ["cart:a", "coupon:a"], Ids(after, "cart"));
    }

    // A route that is in the stack already is not added a second time: the stack goes back to it, and its entry is
    // put in again with the metadata given.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void ARouteThatIsInTheStackIsGoneBackTo(ContextualChange change)
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Push(
            model,
            Push(model, Push(model, Shown(model, new CartRoute("a")), new CheckoutRoute("a"))!, new CouponRoute("a"))!,
            new GiftRoute("a"))!;

        NavigationState? state = model.TryCreateContextualState(current, new CheckoutRoute("a"), Spring, change);

        Assert.NotNull(state);
        StackNode stack = Stack(Host(state), "cart");
        Assert.Equal(["cart:a", "checkout:a"], stack.Entries.Select(entry => entry.Id));
        Assert.Same(Spring, stack.Top.Metadata);
        Assert.Same(Stack(Host(current), "cart").Entries[0], stack.Entries[0]);
    }

    // An entry takes the place of the lowest entry over the root that has its slot, and what was above that entry
    // is gone. A route with no slot is added on top.
    [Fact]
    public void AnEntryTakesThePlaceOfTheEntryThatHasItsSlot()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Push(
            model,
            Push(model, Shown(model, new CatalogRoute("a")), new ProductRoute("a", "1"))!,
            new ReviewRoute("a", "1", "9"))!;

        NavigationState? another = Push(model, current, new ProductRoute("a", "2"));
        NavigationState? noSlot = Push(model, Push(model, current, new CheckoutRoute("a"))!, new CouponRoute("a"));

        Assert.NotNull(another);
        Assert.NotNull(noSlot);
        Assert.Equal(["catalog:a", "product:a:2"], Ids(Host(another), "catalog"));
        Assert.Equal(["cart:a", "checkout:a", "coupon:a"], Ids(Host(noSlot), "cart"));
    }

    // The root of a branch has no slot: a route whose slot is the one the recipe of the root declares is added over
    // the root, and takes the place of an entry over the root that has the slot.
    [Fact]
    public void NoEntryTakesThePlaceOfTheRootByASlot()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home", recipe => recipe.Slot(_ => "slot"))
            .Map<ItemRoute>(
                "home", item => $"item:{item.ItemId}", recipe => recipe.Under(_ => new HomeRoute()).Slot(_ => "slot"))
            .Build();
        NavigationState current = Shown(model, new HomeRoute());

        NavigationState first = Push(model, current, new ItemRoute("1"))!;
        NavigationState second = Push(model, first, new ItemRoute("2"))!;

        Assert.Equal(["home", "item:1"], Ids(Host(first), "home"));
        Assert.Equal(["home", "item:2"], Ids(Host(second), "home"));
    }

    // Slots are compared ordinally and case-sensitively, an empty slot is a slot, and a slot function that returns
    // null gives the route no slot.
    [Fact]
    public void SlotsAreComparedOrdinallyAndANullSlotIsNoSlot()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<ItemRoute>(
                "home",
                item => $"item:{item.ItemId}",
                recipe => recipe.Under(_ => new HomeRoute()).Slot(item => item.ItemId switch
                {
                    "null-1" or "null-2" => null,
                    "empty-1" or "empty-2" => string.Empty,
                    "upper" => "SLOT",
                    _ => "slot",
                }))
            .Build();
        NavigationState current = Shown(model, new HomeRoute());

        NavigationState state = current;
        foreach (string id in new[] { "null-1", "null-2", "lower", "upper", "empty-1" })
            state = Push(model, state, new ItemRoute(id))!;

        NavigationState replaced = Push(model, state, new ItemRoute("empty-2"))!;

        Assert.Equal(
            ["home", "item:null-1", "item:null-2", "item:lower", "item:upper", "item:empty-1"],
            Ids(Host(state), "home"));
        Assert.Equal(
            ["home", "item:null-1", "item:null-2", "item:lower", "item:upper", "item:empty-2"],
            Ids(Host(replaced), "home"));
    }

    // A route whose recipe declares that its parent comes along brings it: the two are added together, the parent
    // under the route and with no metadata. A parent that is in the stack already is gone back to.
    [Fact]
    public void ARouteThatPushesWithItsParentBringsTheParentAlong()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Shown(model, new CatalogRoute("a"));

        NavigationState? state = model.TryCreateContextualState(
            current, new ReviewRoute("a", "1", "9"), Spring, ContextualChange.Push);
        NavigationState? again = model.TryCreateContextualState(
            Push(model, state!, new ReviewRoute("a", "1", "8"))!,
            new ReviewRoute("a", "1", "7"),
            Spring,
            ContextualChange.Push);

        Assert.NotNull(state);
        Assert.NotNull(again);
        StackNode stack = Stack(Host(state), "catalog");
        Assert.Equal(["catalog:a", "product:a:1", "review:a:1:9"], stack.Entries.Select(entry => entry.Id));
        Assert.Equal(new ProductRoute("a", "1"), stack.Entries[1].Route);
        Assert.Same(RouteMetadata.Empty, stack.Entries[1].Metadata);
        Assert.Same(Spring, stack.Entries[2].Metadata);
        Assert.Equal(["catalog:a", "product:a:1", "review:a:1:7"], Ids(Host(again), "catalog"));
    }

    // Where every parent comes along, the root of the branch is among the entries that are added: they take its
    // place, so the stack still begins with the root, which is put in again with no metadata.
    [Fact]
    public void ParentsThatComeAlongAsFarAsTheRootTakeThePlaceOfTheRoot()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<ItemRoute>(
                "home",
                item => $"item:{item.ItemId}",
                recipe => recipe.Under(_ => new HomeRoute()).PushesWithParent())
            .Map<DetailRoute>(
                "home",
                detail => $"detail:{detail.ItemId}",
                recipe => recipe.Under(detail => new ItemRoute(detail.ItemId)).PushesWithParent())
            .Build();
        NavigationState shown = model.CreateCanonicalState(
            NavigationState.Empty, new HomeRoute(), Spring, windowId: null);
        NavigationState current = Push(model, shown, new ItemRoute("1"))!;

        NavigationState? state = model.TryCreateContextualState(
            current, new DetailRoute("2"), Spring, ContextualChange.Push);

        Assert.NotNull(state);
        StackNode stack = Stack(Host(state), "home");
        Assert.Equal(["home", "item:2", "detail:2"], stack.Entries.Select(entry => entry.Id));
        Assert.Same(RouteMetadata.Empty, stack.Entries[0].Metadata);
        Assert.Same(RouteMetadata.Empty, stack.Entries[1].Metadata);
        Assert.Same(Spring, stack.Entries[2].Metadata);
    }

    // A change is made only in a host of the model with no modal over it. Anywhere else the model declines.
    [Theory]
    [InlineData("no window")]
    [InlineData("a stack")]
    [InlineData("a host with another id")]
    [InlineData("a host whose id differs in case")]
    [InlineData("a modal")]
    [InlineData("a branch missing")]
    [InlineData("a branch more")]
    [InlineData("branches in another order")]
    [InlineData("a branch id in another case")]
    [InlineData("a branch that holds no stack")]
    [InlineData("a first branch that holds no stack")]
    [InlineData("a stack with another id")]
    [InlineData("an entry the model does not map")]
    [InlineData("an entry of another branch")]
    public void AChangeIsDeclinedWhereTheActiveWindowDoesNotShowAHostOfTheModel(string shows)
    {
        BranchHostNavigationModel model = Shop();
        NavigationBranch home = Branch("home", "home", new RouteEntry("store:a", new StoreRoute("a")));
        NavigationBranch catalog = Branch("catalog", "catalog", new RouteEntry("catalog:a", new CatalogRoute("a")));
        NavigationBranch cart = Branch("cart", "cart", new RouteEntry("cart:a", new CartRoute("a")));
        var good = new BranchHostNode("tabs", [home, catalog, cart], "home");
        RouteEntry help = new("help", new HelpRoute());
        NavigationState current = shows switch
        {
            "no window" => NavigationState.Empty,
            "a stack" => new NavigationState([new WindowNode("main", (StackNode)catalog.Content)]),
            "a host with another id" => State(new BranchHostNode("other", [home, catalog, cart], "home")),
            "a host whose id differs in case" => State(new BranchHostNode("TABS", [home, catalog, cart], "home")),
            "a modal" => new NavigationState([new WindowNode("main", good, [new ModalNode("modal", help)])]),
            "a branch missing" => State(new BranchHostNode("tabs", [home, catalog], "home")),
            "a branch more" => State(
                new BranchHostNode("tabs", [home, catalog, cart, Branch("more", "more", help)], "home")),
            "branches in another order" => State(new BranchHostNode("tabs", [catalog, home, cart], "home")),
            "a branch id in another case" => State(
                new BranchHostNode(
                    "tabs",
                    [home, catalog, Branch("CART", "cart", new RouteEntry("cart:a", new CartRoute("a")))],
                    "home")),
            "a branch that holds no stack" => State(
                new BranchHostNode(
                    "tabs",
                    [home, catalog, new NavigationBranch("cart", new SplitNode("cart", (StackNode)cart.Content))],
                    "home")),
            "a first branch that holds no stack" => State(
                new BranchHostNode(
                    "tabs",
                    [new NavigationBranch("home", new SplitNode("home", (StackNode)home.Content)), catalog, cart],
                    "catalog")),
            "a stack with another id" => State(
                new BranchHostNode(
                    "tabs",
                    [home, catalog, Branch("cart", "CART", new RouteEntry("cart:a", new CartRoute("a")))],
                    "home")),
            "an entry the model does not map" => State(
                new BranchHostNode(
                    "tabs",
                    [home, catalog, Branch("cart", "cart", new RouteEntry("cart:a", new CartRoute("a")), help)],
                    "home")),
            _ => State(
                new BranchHostNode(
                    "tabs",
                    [
                        home,
                        catalog,
                        Branch(
                            "cart",
                            "cart",
                            new RouteEntry("cart:a", new CartRoute("a")),
                            new RouteEntry("product:a:1", new ProductRoute("a", "1"))),
                    ],
                    "home")),
        };

        Assert.Null(Push(model, current, new ProductRoute("a", "2")));
        Assert.Null(Replace(model, current, new CatalogRoute("a")));
        Assert.NotNull(Push(model, State(good), new ProductRoute("a", "2")));
    }

    // Where the active window does not show a host of the model, the model declines without calling a function of
    // the model: a root function that would throw is not called.
    [Fact]
    public void NoFunctionOfTheModelIsCalledWhereTheWindowDoesNotShowAHostOfTheModel()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => throw new InvalidTimeZoneException("root"))
            .Map<HomeRoute>("home", _ => throw new InvalidTimeZoneException("entry id"))
            .Build();
        var other = new NavigationState([Other("main")]);

        Assert.Null(Push(model, NavigationState.Empty, new HomeRoute()));
        Assert.Null(Replace(model, other, new HomeRoute()));
    }

    // Which branch is selected, and which is the default one, does not make a host another model's: a host with
    // no default branch is changed, and still has none.
    [Fact]
    public void AHostWithAnotherDefaultBranchIsChangedAndKeepsIt()
    {
        BranchHostNavigationModel model = Shop();
        BranchHostNode shown = Host(Shown(model, new CatalogRoute("a")));
        NavigationState none = State(new BranchHostNode("tabs", shown.Branches, "cart"));
        NavigationState other = State(new BranchHostNode("tabs", shown.Branches, "cart", "cart"));

        NavigationState? withNone = Push(model, none, new ProductRoute("a", "1"));
        NavigationState? withOther = Push(model, other, new ProductRoute("a", "1"));

        Assert.NotNull(withNone);
        Assert.NotNull(withOther);
        Assert.Null(Host(withNone).DefaultBranchId);
        Assert.Equal("cart", Host(withOther).DefaultBranchId);
        Assert.Equal("catalog", Host(withOther).SelectedBranchId);
    }

    // A change is made only where the stack of the route's branch begins with the root of that branch for the
    // route. A host that was made for other roots, as for another store, is not changed: the model declines, for a
    // route that is shown over the root and for the root itself.
    [Theory]
    [InlineData(ContextualChange.Push)]
    [InlineData(ContextualChange.ReplaceTop)]
    public void AChangeIsDeclinedWhereTheBranchWasMadeForAnotherRoot(ContextualChange change)
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Push(model, Shown(model, new CatalogRoute("a")), new ProductRoute("a", "1"))!;

        Assert.Null(model.TryCreateContextualState(current, new ProductRoute("b", "1"), Spring, change));
        Assert.Null(model.TryCreateContextualState(current, new CatalogRoute("b"), Spring, change));
        Assert.Null(model.TryCreateContextualState(current, new CheckoutRoute("b"), Spring, change));
        Assert.NotNull(model.TryCreateContextualState(current, new CheckoutRoute("a"), Spring, change));
    }

    // Only the root function of the branch the route is mapped to is called, with the route that is asked for, and
    // the route at the bottom of the stack is asked whether it is equal to what the function returns, once.
    [Fact]
    public void TheRootFunctionOfTheRoutesBranchIsAskedAndTheBottomOfItsStackIsCompared()
    {
        var called = new List<(string Branch, AppRoute Route)>();
        AskedRoute returned = new();
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", route => Record("home", route, new HomeRoute()))
            .Branch("asked", route => Record("asked", route, returned))
            .Map<HomeRoute>("home", _ => "home")
            .Map<AskedRoute>("asked", _ => "asked")
            .Map<ItemRoute>("asked", item => $"item:{item.ItemId}", recipe => recipe.Under(_ => new AskedRoute()))
            .Build();
        AskedRoute bottom = new();
        NavigationState current = State(
            new BranchHostNode(
                "tabs",
                [
                    Branch("home", "home", new RouteEntry("home", new HomeRoute())),
                    Branch("asked", "asked", new RouteEntry("asked", bottom)),
                ],
                "home"));
        ItemRoute route = new("1");

        NavigationState? state = Push(model, current, route);

        Assert.NotNull(state);
        (string branch, AppRoute given) = Assert.Single(called);
        Assert.Equal("asked", branch);
        Assert.Same(route, given);
        Assert.Equal(1, bottom.TimesAsked);
        Assert.Equal(0, returned.TimesAsked);
        Assert.Same(bottom, Stack(Host(state), "asked").Entries[0].Route);

        AppRoute Record(string id, AppRoute asked, AppRoute root)
        {
            called.Add((id, asked));
            return root;
        }
    }

    // A root function that makes a mistake fails the change as it fails a canonical state: the model throws, and
    // does not decline.
    [Theory]
    [InlineData("none", NoRootMessage)]
    [InlineData("unmapped", UnmappedRootMessage)]
    [InlineData("another branch", RootOfAnotherBranchMessage)]
    [InlineData("with a parent", RootWithAParentMessage)]
    public void ARootFunctionThatMakesAMistakeIsRefused(string mistake, string message)
    {
        var wrong = false;
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("catalog", _ => !wrong ? new CatalogRoute("a") : mistake switch
            {
                "none" => null!,
                "unmapped" => new HelpRoute(),
                "another branch" => new HomeRoute(),
                _ => new ProductRoute("a", "0"),
            })
            .Map<HomeRoute>("home", _ => "home")
            .Map<CatalogRoute>("catalog", _ => "catalog")
            .Map<ProductRoute>(
                "catalog",
                product => $"product:{product.ProductId}",
                recipe => recipe.Under(_ => new CatalogRoute("a")))
            .Build();
        NavigationState current = Shown(model, new CatalogRoute("a"));
        wrong = true;

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => Push(model, current, new ProductRoute("a", "1")));

        Assert.Equal(message, exception.Message);
    }

    // A route with no parent is the root of its branch. One that is not equal to the root its branch declares for it
    // is a mistake, for a change as for a canonical state, and so is a parent that comes along with no parent of
    // its own and is not that root.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARouteWithNoParentThatIsNotTheRootOfItsBranchIsRefused(bool asAParentThatComesAlong)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<HelpRoute>("home", _ => "help")
            .Map<ItemRoute>(
                "home",
                item => $"item:{item.ItemId}",
                recipe => recipe.Under(_ => new HelpRoute()).PushesWithParent())
            .Build();
        NavigationState current = Shown(model, new HomeRoute());
        AppRoute route = asAParentThatComesAlong ? new ItemRoute("1") : new HelpRoute();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => Push(model, current, route));

        Assert.Equal(NotTheRootMessage, exception.Message);
    }

    // A parent that comes along is a route the model maps to the branch of the route. A parent that does not come
    // along is not asked for, so a mistake of its function is not found.
    [Theory]
    [InlineData("none", NoParentMessage)]
    [InlineData("unmapped", UnmappedParentMessage)]
    [InlineData("another branch", ParentOfAnotherBranchMessage)]
    public void AParentThatComesAlongMustBeMappedToTheBranchOfTheRoute(string mistake, string message)
    {
        BranchHostNavigationModel Model(bool comesAlong) => new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("other", _ => new OtherRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<OtherRoute>("other", _ => "other")
            .Map<ItemRoute>(
                "home",
                item => $"item:{item.ItemId}",
                recipe =>
                {
                    recipe.Under(_ => mistake switch
                    {
                        "none" => null!,
                        "unmapped" => new HelpRoute(),
                        _ => new OtherRoute(),
                    });
                    if (comesAlong)
                        recipe.PushesWithParent();
                })
            .Build();
        NavigationState current = Shown(Model(false), new HomeRoute());

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => Push(Model(true), current, new ItemRoute("1")));
        NavigationState? alone = Push(Model(false), current, new ItemRoute("1"));

        Assert.Equal(message, exception.Message);
        Assert.NotNull(alone);
        Assert.Equal(["home", "item:1"], Ids(Host(alone), "home"));
    }

    // Up to 64 entries are added for one route, and more are refused.
    [Fact]
    public void MoreThanSixtyFourAddedEntriesAreRefused()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<LevelRoute>(
                "home",
                level => $"level:{level.Depth}",
                recipe => recipe
                    .Under(level => level.Depth > 1 ? new LevelRoute(level.Depth - 1) : new HomeRoute())
                    .PushesWithParent())
            .Build();
        NavigationState current = Shown(model, new HomeRoute());

        NavigationState? deepest = Push(model, current, new LevelRoute(63));
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => Push(model, current, new LevelRoute(64)));

        Assert.NotNull(deepest);
        Assert.Equal(64, Stack(Host(deepest), "home").Entries.Count);
        Assert.Equal(TooDeepMessage, exception.Message);
    }

    // The rules for ids hold for the entries a change makes: an id that is blank, an id that two of them share, an
    // id that the window uses for another route, in the stack or in another branch, and an id of another window.
    [Theory]
    [InlineData("blank", BlankIdMessage)]
    [InlineData("twice", SameIdTwiceMessage)]
    [InlineData("another route in the stack", OtherRouteMessage)]
    [InlineData("another route in another branch", OtherRouteMessage)]
    [InlineData("another window", OtherWindowMessage)]
    public void AnAddedEntryWhoseIdBreaksTheRulesIsRefused(string mistake, string message)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("other", _ => new OtherRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<OtherRoute>("other", _ => "other")
            .Map<ItemRoute>(
                "home",
                item => mistake switch
                {
                    "blank" => " ",
                    "twice" => "detail",
                    "another route in the stack" => "home",
                    "another route in another branch" => "other",
                    "another window" => "elsewhere",
                    _ => $"item:{item.ItemId}",
                },
                recipe => recipe.Under(_ => new HomeRoute()))
            .Map<DetailRoute>(
                "home",
                _ => "detail",
                recipe => recipe.Under(detail => new ItemRoute(detail.ItemId)).PushesWithParent())
            .Build();
        NavigationState current = Shown(model, new HomeRoute()).AddWindow(
            new WindowNode("second", new StackNode("stack", [new RouteEntry("elsewhere", new ItemRoute("1"))])));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => Push(model, current, new DetailRoute("1")));

        Assert.Equal(message, exception.Message);
    }

    // An entry that is carried over is an entry of the current state and is not asked whether its route is equal.
    // The route of an entry that is gone back to is asked, once.
    [Fact]
    public void OnlyTheRouteOfAnEntryThatIsGoneBackToIsAskedWhetherTheRoutesAreEqual()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<AskedItemRoute>(
                "home", item => $"asked:{item.Name}", recipe => recipe.Under(_ => new HomeRoute()))
            .Build();
        AskedItemRoute carried = new("carried");
        AskedItemRoute there = new("there");
        NavigationState current = Push(model, Push(model, Shown(model, new HomeRoute()), carried)!, there)!;
        AskedItemRoute asked = new("there");

        NavigationState? state = Push(model, current, asked);

        Assert.NotNull(state);
        Assert.Equal(0, carried.TimesAsked);
        Assert.Equal(1, there.TimesAsked);
        Assert.Equal(0, asked.TimesAsked);
        Assert.Same(asked, Stack(Host(state), "home").Top.Route);
    }

    // An exception from a function of the model is not the model's: it comes out unchanged.
    [Theory]
    [InlineData("entry id")]
    [InlineData("parent")]
    [InlineData("root")]
    [InlineData("slot")]
    [InlineData("slot of an entry")]
    public void AnExceptionFromAFunctionOfTheModelComesOutUnchanged(string from)
    {
        var thrown = new InvalidTimeZoneException("function");
        var armed = false;
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => armed && from == "root" ? throw thrown : new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<ItemRoute>(
                "home",
                item => armed && from == "entry id" ? throw thrown : $"item:{item.ItemId}",
                recipe => recipe
                    .Under(_ => new HomeRoute())
                    .Slot(item => armed && from == "slot of an entry" && item.ItemId == "1"
                        ? throw thrown
                        : item.ItemId))
            .Map<DetailRoute>(
                "home",
                detail => $"detail:{detail.ItemId}",
                recipe => recipe
                    .Under(detail => armed && from == "parent" ? throw thrown : new ItemRoute(detail.ItemId))
                    .Slot(_ => armed && from == "slot" ? throw thrown : "other")
                    .PushesWithParent())
            .Build();
        NavigationState current = Push(model, Shown(model, new HomeRoute()), new ItemRoute("1"))!;
        armed = true;

        InvalidTimeZoneException exception = Assert.Throws<InvalidTimeZoneException>(
            () => Push(model, current, new DetailRoute("2")));

        Assert.Same(thrown, exception);
    }

    // Where the root is among the entries that are added, they are the whole stack, also where the root that was
    // there has another id: it is not kept under them. The same holds for the root that is asked for itself.
    [Fact]
    public void EntriesThatBeginWithTheRootAreTheWholeStackWhateverIdTheRootHad()
    {
        BranchHostNavigationModel model = Chain(_ => null);
        NavigationState current = State(
            new BranchHostNode(
                "tabs",
                [
                    Branch(
                        "home",
                        "home",
                        new RouteEntry("old-home", new HomeRoute()),
                        new RouteEntry("item:1", new ItemRoute("1"))),
                ],
                "home"));

        NavigationState? pushed = Push(model, current, new DetailRoute("2"));
        NavigationState? root = Push(model, current, new HomeRoute());

        Assert.NotNull(pushed);
        Assert.NotNull(root);
        Assert.Equal(["home", "item:2", "detail:2"], Ids(Host(pushed), "home"));
        Assert.Equal(["home"], Ids(Host(root), "home"));
    }

    // The root of a branch has no slot: the slot function of its recipe is not called, for the root that is there,
    // for the root that is asked for, or for a root that comes along.
    [Fact]
    public void TheSlotFunctionOfARootIsNotCalled()
    {
        BranchHostNavigationModel model = Chain(_ => throw new InvalidTimeZoneException("slot of a root"));
        NavigationState current = Shown(model, new HomeRoute());

        NavigationState alone = Push(model, current, new PlainRoute("1"))!;
        NavigationState along = Push(model, alone, new DetailRoute("2"))!;
        NavigationState root = Replace(model, along, new HomeRoute())!;

        Assert.Equal(["home", "plain:1"], Ids(Host(alone), "home"));
        Assert.Equal(["home", "item:2", "detail:2"], Ids(Host(along), "home"));
        Assert.Equal(["home"], Ids(Host(root), "home"));
    }

    // The entries are put into the stack, with the slot functions that needs, before their ids are checked: where a
    // slot function throws, its exception comes out, and an id that two of the entries share is not found. A mistake
    // of making the entries, as an id that is blank, is found before any slot function is called.
    [Fact]
    public void TheSlotFunctionsAreCalledAfterTheEntriesAreMadeAndBeforeTheirIdsAreChecked()
    {
        var thrown = new InvalidTimeZoneException("slot");
        var blank = false;
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<PlainRoute>("home", plain => $"plain:{plain.Name}", recipe => recipe.Under(_ => new HomeRoute()))
            .Map<ItemRoute>(
                "home", _ => blank ? " " : "same", recipe => recipe.Under(_ => new HomeRoute()).Slot(_ => throw thrown))
            .Map<DetailRoute>(
                "home",
                _ => "same",
                recipe => recipe.Under(detail => new ItemRoute(detail.ItemId)).PushesWithParent())
            .Build();
        NavigationState current = Push(model, Shown(model, new HomeRoute()), new PlainRoute("a"))!;

        InvalidTimeZoneException fromTheSlot = Assert.Throws<InvalidTimeZoneException>(
            () => Push(model, current, new DetailRoute("1")));
        blank = true;
        InvalidOperationException fromTheId = Assert.Throws<InvalidOperationException>(
            () => Push(model, current, new DetailRoute("1")));

        Assert.Same(thrown, fromTheSlot);
        Assert.Equal(BlankIdMessage, fromTheId.Message);
    }

    // A route with no parent is the root of its branch, so the model has one at the bottom of a stack only. A stack
    // that has one over its bottom entry is not the model's: the model declines, and the slot function of that
    // route is not called.
    [Fact]
    public void AStackWithARouteThatHasNoParentOverItsBottomEntryIsNotTheModels()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<HelpRoute>("home", _ => "help", recipe => recipe.Slot(_ => throw new InvalidTimeZoneException("slot")))
            .Map<PlainRoute>(
                "home", plain => $"plain:{plain.Name}", recipe => recipe.Under(_ => new HomeRoute()).Slot(_ => "slot"))
            .Build();
        NavigationState current = State(
            new BranchHostNode(
                "tabs",
                [
                    Branch(
                        "home",
                        "home",
                        new RouteEntry("home", new HomeRoute()),
                        new RouteEntry("help", new HelpRoute())),
                ],
                "home"));

        Assert.Null(Push(model, current, new PlainRoute("a")));
        Assert.Null(Replace(model, current, new HomeRoute()));
    }

    // The slot of an entry of the stack is asked for at most once in one change, however many entries are added,
    // and the slot of an entry that is added once.
    [Fact]
    public void TheSlotOfAnEntryIsAskedForAtMostOnceInOneChange()
    {
        var calls = new List<string>();
        var counting = false;
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<PlainRoute>(
                "home",
                plain => $"plain:{plain.Name}",
                recipe => recipe.Under(_ => new HomeRoute()).Slot(plain => Slot($"plain:{plain.Name}")))
            .Map<ItemRoute>(
                "home",
                item => $"item:{item.ItemId}",
                recipe => recipe.Under(_ => new PlainRoute("a")).Slot(_ => Slot("item")).PushesWithParent())
            .Map<DetailRoute>(
                "home",
                detail => $"detail:{detail.ItemId}",
                recipe => recipe
                    .Under(detail => new ItemRoute(detail.ItemId))
                    .Slot(_ => Slot("detail"))
                    .PushesWithParent())
            .Build();
        NavigationState current = Shown(model, new HomeRoute());
        foreach (string name in new[] { "x", "y", "z" })
            current = Push(model, current, new PlainRoute(name))!;

        counting = true;
        NavigationState? state = Push(model, current, new DetailRoute("1"));

        Assert.NotNull(state);
        Assert.Equal(
            ["home", "plain:x", "plain:y", "plain:z", "plain:a", "item:1", "detail:1"], Ids(Host(state), "home"));
        Assert.Equal(
            ["detail", "item", "plain:a", "plain:x", "plain:y", "plain:z"], calls.Order(StringComparer.Ordinal));

        string Slot(string slot)
        {
            if (counting)
                calls.Add(slot);

            return slot;
        }
    }

    // A slot function is called only where its answer can change where the entries are put. Once the entry just
    // over the root is the one whose place is taken, no entry can lower the place, and the slot function of an entry
    // that is added after it is not called. With only the root in the stack none is called at all.
    [Fact]
    public void ASlotFunctionIsNotCalledOnceThePlaceJustOverTheRootIsTaken()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<ItemRoute>("home", item => $"item:{item.ItemId}", recipe => recipe.Under(_ => new HomeRoute()))
            .Map<DetailRoute>(
                "home",
                detail => $"detail:{detail.ItemId}",
                recipe => recipe
                    .Under(detail => new ItemRoute(detail.ItemId))
                    .Slot(_ => throw new InvalidTimeZoneException("slot"))
                    .PushesWithParent())
            .Build();
        NavigationState root = Shown(model, new HomeRoute());
        NavigationState item = Push(model, root, new ItemRoute("1"))!;

        NavigationState? overTheRoot = Push(model, root, new DetailRoute("1"));
        NavigationState? overItsParent = Push(model, item, new DetailRoute("1"));

        Assert.NotNull(overTheRoot);
        Assert.NotNull(overItsParent);
        Assert.Equal(["home", "item:1", "detail:1"], Ids(Host(overTheRoot), "home"));
        Assert.Equal(["home", "item:1", "detail:1"], Ids(Host(overItsParent), "home"));
    }

    // An entry of another branch shows a route of that branch, so an entry that is made is never the same
    // occurrence: its id is refused, and the route of the entry that is there is not asked whether it is equal. The
    // same holds for the id of the root of the branch, where the root is not among the entries that are added.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnIdOfAnEntryThatIsKeptElsewhereInTheHostIsRefusedWithoutAskingItsRoute(bool ofTheRoot)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Branch("asked", _ => new OtherRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<OtherRoute>("asked", _ => "other")
            .Map<AskedItemRoute>("asked", _ => "same", recipe => recipe.Under(_ => new OtherRoute()))
            .Map<ItemRoute>(
                "home", _ => ofTheRoot ? "home" : "same", recipe => recipe.Under(_ => new HomeRoute()))
            .Build();
        AskedItemRoute kept = new("kept");
        NavigationState current = Push(model, Push(model, Shown(model, new HomeRoute()), kept)!, new HomeRoute())!;

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => Push(model, current, new ItemRoute("1")));

        Assert.Equal(OtherRouteMessage, exception.Message);
        Assert.Equal(0, kept.TimesAsked);
    }

    // The entries of a change are made for the active window, whichever it is: an id function that takes the id of
    // the window is given that id, and an entry of that window that is gone back to is the same occurrence.
    [Fact]
    public void TheEntriesOfAChangeAreMadeForTheActiveWindow()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", (_, windowId) => $"{windowId}/home")
            .Map<ItemRoute>(
                "home",
                (item, windowId) => $"{windowId}/item:{item.ItemId}",
                recipe => recipe.Under(_ => new HomeRoute()))
            .Build();
        NavigationState main = Shown(model, new HomeRoute());
        NavigationState current = model.CreateCanonicalState(
            Push(model, main, new ItemRoute("1"))!, new HomeRoute(), RouteMetadata.Empty, windowId: "second");

        NavigationState first = Push(model, current, new ItemRoute("1"))!;
        NavigationState? again = model.TryCreateContextualState(
            first, new ItemRoute("1"), Spring, ContextualChange.Push);

        Assert.NotNull(again);
        Assert.Equal("second", again.ActiveWindowId);
        Assert.Equal(["second/home", "second/item:1"], Ids(Host(again), "home"));
        Assert.Same(Spring, Stack(Host(again), "home").Top.Metadata);
        Assert.Equal(
            ["main/home", "main/item:1"], Ids((BranchHostNode)again.Windows[0].Root!, "home"));
    }

    // A route that is on top with its parent under it, and brings that parent along, takes the place of the parent:
    // both are put in again, the parent with no metadata, and nothing is added a second time.
    [Fact]
    public void ARouteAndItsParentThatAreBothInTheStackAreNotAddedASecondTime()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState product = model.TryCreateContextualState(
            Shown(model, new CatalogRoute("a")), new ProductRoute("a", "1"), Spring, ContextualChange.Push)!;
        NavigationState current = Push(model, product, new ReviewRoute("a", "1", "9"))!;

        NavigationState? state = Push(model, current, new ReviewRoute("a", "1", "9"));

        Assert.NotNull(state);
        StackNode stack = Stack(Host(state), "catalog");
        Assert.Equal(["catalog:a", "product:a:1", "review:a:1:9"], stack.Entries.Select(entry => entry.Id));
        Assert.Same(Spring, Stack(Host(product), "catalog").Entries[1].Metadata);
        Assert.Same(RouteMetadata.Empty, Stack(Host(current), "catalog").Entries[1].Metadata);
        Assert.Same(RouteMetadata.Empty, stack.Entries[1].Metadata);
        Assert.Same(RouteMetadata.Empty, stack.Entries[2].Metadata);
    }

    // For a replacement the top is taken off before the entries are put in. Where the top is the parent that comes
    // along, it is added again with the route, under the id it had.
    [Fact]
    public void AReplaceOfTheParentThatComesAlongAddsItAgainWithTheRoute()
    {
        BranchHostNavigationModel model = Shop();
        NavigationState current = Push(model, Shown(model, new CatalogRoute("a")), new ProductRoute("a", "1"))!;

        NavigationState? state = Replace(model, current, new ReviewRoute("a", "1", "9"));

        Assert.NotNull(state);
        Assert.Equal(["catalog:a", "product:a:1", "review:a:1:9"], Ids(Host(state), "catalog"));
    }

    // An entry for an equal route under another id is treated as any other entry is: where it is above the entry
    // whose place is taken, it is gone with the others above that entry.
    [Fact]
    public void AnEntryForAnEqualRouteUnderAnotherIdIsGoneWhereItIsAboveThePlaceThatIsTaken()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<PlainRoute>("home", plain => $"plain:{plain.Name}", recipe => recipe.Under(_ => new HomeRoute()))
            .Build();
        NavigationState current = State(
            new BranchHostNode(
                "tabs",
                [
                    Branch(
                        "home",
                        "home",
                        new RouteEntry("home", new HomeRoute()),
                        new RouteEntry("plain:a", new PlainRoute("a")),
                        new RouteEntry("restored/plain:a", new PlainRoute("a"))),
                ],
                "home"));

        NavigationState? state = Push(model, current, new PlainRoute("a"));

        Assert.NotNull(state);
        Assert.Equal(["home", "plain:a"], Ids(Host(state), "home"));
    }

    // An entry is found by its id or its slot, never by its route. An entry that shows an equal route under another
    // id, as in a state the model did not make, is another occurrence. With nothing under it that the route takes
    // the place of, it stays, and the route is added as well. Where it has the slot of the route, the route takes
    // its place.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEntryForAnEqualRouteUnderAnotherIdIsAnotherOccurrence(bool withASlot)
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<PlainRoute>(
                "home",
                plain => $"plain:{plain.Name}",
                recipe => recipe.Under(_ => new HomeRoute()).Slot(_ => withASlot ? "plain" : null))
            .Build();
        NavigationState current = State(
            new BranchHostNode(
                "tabs",
                [
                    Branch(
                        "home",
                        "home",
                        new RouteEntry("home", new HomeRoute()),
                        new RouteEntry("restored/plain:a", new PlainRoute("a"))),
                ],
                "home"));

        NavigationState? state = Push(model, current, new PlainRoute("a"));

        Assert.NotNull(state);
        Assert.Equal(
            withASlot ? ["home", "plain:a"] : ["home", "restored/plain:a", "plain:a"], Ids(Host(state), "home"));
    }

    // Ids are compared ordinally and case-sensitively: a route whose id differs only in case from one in the stack
    // is another occurrence, and is added.
    [Fact]
    public void AnIdThatDiffersOnlyInCaseFromOneInTheStackIsAnotherId()
    {
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home")
            .Map<PlainRoute>("home", plain => $"plain:{plain.Name}", recipe => recipe.Under(_ => new HomeRoute()))
            .Build();
        NavigationState current = Push(model, Shown(model, new HomeRoute()), new PlainRoute("a"))!;

        NavigationState? state = Push(model, current, new PlainRoute("A"));

        Assert.NotNull(state);
        Assert.Equal(["home", "plain:a", "plain:A"], Ids(Host(state), "home"));
    }

    // A route with no parent that is asked for is itself asked whether it is equal to the root its branch declares
    // for it, once, after the route at the bottom of the stack has been asked.
    [Fact]
    public void ARouteWithNoParentIsAskedWhetherItIsTheRootOfItsBranch()
    {
        AskedRoute returned = new();
        BranchHostNavigationModel model = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("asked", _ => returned)
            .Map<AskedRoute>("asked", _ => "asked")
            .Build();
        AskedRoute bottom = new();
        NavigationState current = State(
            new BranchHostNode("tabs", [Branch("asked", "asked", new RouteEntry("asked", bottom))], "asked"));
        AskedRoute route = new();

        NavigationState? state = Push(model, current, route);

        Assert.NotNull(state);
        Assert.Equal(1, route.TimesAsked);
        Assert.Equal(0, returned.TimesAsked);
        Assert.Same(route, Stack(Host(state), "asked").Top.Route);
    }

    // A model with one tab: home is its root, a plain route is shown over home, an item brings home along, and a
    // detail brings its item along. The recipe of home declares the slot function given.
    private static BranchHostNavigationModel Chain(Func<HomeRoute, string?> slotOfTheRoot)
    {
        return new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("home", _ => new HomeRoute())
            .Map<HomeRoute>("home", _ => "home", recipe => recipe.Slot(slotOfTheRoot))
            .Map<PlainRoute>(
                "home", plain => $"plain:{plain.Name}", recipe => recipe.Under(_ => new HomeRoute()).Slot(_ => "plain"))
            .Map<ItemRoute>(
                "home",
                item => $"item:{item.ItemId}",
                recipe => recipe.Under(_ => new HomeRoute()).PushesWithParent().PushesWithParent())
            .Map<DetailRoute>(
                "home",
                detail => $"detail:{detail.ItemId}",
                recipe => recipe.Under(detail => new ItemRoute(detail.ItemId)).Slot(_ => "detail").PushesWithParent())
            .Build();
    }

    // A model for a shop with three tabs. The root of each tab is of the store of the route that is asked for. A
    // product is shown over the catalog of its store and has a slot, and a review brings its product along. The
    // checkout, a coupon and a gift are shown over the cart.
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
                recipe => recipe.Under(product => new CatalogRoute(product.StoreId)).Slot(_ => "product"))
            .Map<ReviewRoute>(
                "catalog",
                review => $"review:{review.StoreId}:{review.ProductId}:{review.ReviewId}",
                recipe => recipe
                    .Under(review => new ProductRoute(review.StoreId, review.ProductId))
                    .PushesWithParent())
            .Map<CartRoute>("cart", cart => $"cart:{cart.StoreId}")
            .Map<CheckoutRoute>(
                "cart", checkout => $"checkout:{checkout.StoreId}", recipe => recipe.Under(Cart))
            .Map<CouponRoute>("cart", coupon => $"coupon:{coupon.StoreId}", recipe => recipe.Under(Cart))
            .Map<GiftRoute>("cart", gift => $"gift:{gift.StoreId}", recipe => recipe.Under(Cart))
            .Build();

        static AppRoute Cart(StoreScopedRoute route) => new CartRoute(route.StoreId);
    }

    private static NavigationState Shown(BranchHostNavigationModel model, AppRoute route)
    {
        return model.CreateCanonicalState(NavigationState.Empty, route, RouteMetadata.Empty, windowId: null);
    }

    private static NavigationState? Push(BranchHostNavigationModel model, NavigationState state, AppRoute route)
    {
        return model.TryCreateContextualState(state, route, RouteMetadata.Empty, ContextualChange.Push);
    }

    private static NavigationState? Replace(BranchHostNavigationModel model, NavigationState state, AppRoute route)
    {
        return model.TryCreateContextualState(state, route, RouteMetadata.Empty, ContextualChange.ReplaceTop);
    }

    private static NavigationState State(BranchHostNode host)
    {
        return new NavigationState([new WindowNode("main", host)]);
    }

    private static NavigationBranch Branch(string branchId, string stackId, params RouteEntry[] entries)
    {
        return new NavigationBranch(branchId, new StackNode(stackId, entries));
    }

    // A window that shows something no model of these tests made, under an id none of them uses.
    private static WindowNode Other(string windowId)
    {
        return new WindowNode(windowId, new StackNode("other", [new RouteEntry($"help-{windowId}", new HelpRoute())]));
    }

    private static BranchHostNode Host(NavigationState state)
    {
        return (BranchHostNode)state.ActiveWindow!.Root!;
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

    private sealed record CheckoutRoute(string StoreId) : StoreScopedRoute(StoreId);

    private sealed record CouponRoute(string StoreId) : StoreScopedRoute(StoreId);

    private sealed record GiftRoute(string StoreId) : StoreScopedRoute(StoreId);

    private sealed record ProductRoute(string StoreId, string ProductId) : StoreScopedRoute(StoreId);

    private sealed record ReviewRoute(string StoreId, string ProductId, string ReviewId) : StoreScopedRoute(StoreId);

    private sealed record HomeRoute : AppRoute;

    private sealed record OtherRoute : AppRoute;

    private sealed record HelpRoute : AppRoute;

    private sealed record ItemRoute(string ItemId) : AppRoute;

    private sealed record DetailRoute(string ItemId) : AppRoute;

    private sealed record PlainRoute(string Name) : AppRoute;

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

    // A route with a name that counts how often it is asked whether it equals another, and compares the names.
    private sealed record AskedItemRoute(string Name) : AppRoute
    {
        public int TimesAsked { get; private set; }

        public bool Equals(AskedItemRoute? other)
        {
            TimesAsked++;
            return other is not null && Name == other.Name;
        }

        public override int GetHashCode()
        {
            return 0;
        }
    }
}
