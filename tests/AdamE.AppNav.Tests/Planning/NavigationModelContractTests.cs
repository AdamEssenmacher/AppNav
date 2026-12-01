using AdamE.AppNav.Planning;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

// The model contract is an interface, with no code of its own to test, and what a planner does with a model is that
// planner's to test. These tests check the other side: that a model can be written, as an app writes one, that keeps
// every rule the contract gives a model, from nothing but what the contract hands it. Each test names one rule and
// shows a model keeping it.
public sealed class NavigationModelContractTests
{
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");

    [Fact]
    public void AModelCanSayWhichRoutesItShowsFromTheRouteAlone()
    {
        INavigationModel model = new ShopModel();

        Assert.True(model.Maps(new SettingsRoute()));
        Assert.True(model.Maps(new ProductRoute("42")));
        Assert.True(model.Maps(new ProductRoute("42")));
        Assert.False(model.Maps(new SearchRoute()));
    }

    // The declared shape does not depend on what the app shows: from a state with no window, where there is no active
    // window to mean, the model makes a window of its own and shows the route in its declared shape, with the metadata
    // on the entry made for the route and none on the entry under it.
    [Fact]
    public void AModelCanMakeTheCanonicalStateFromAStateWithNoWindow()
    {
        INavigationModel model = new ShopModel();
        ProductRoute route = new("42");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState state = model.CreateCanonicalState(NavigationState.Empty, route, metadata, windowId: null);

        Assert.Equal("main", state.ActiveWindowId);
        var stack = Assert.IsType<StackNode>(Assert.Single(state.Windows).Root);
        Assert.Equal(2, stack.Entries.Count);
        Assert.Equal(new SettingsRoute(), stack.Entries[0].Route);
        Assert.Same(RouteMetadata.Empty, stack.Entries[0].Metadata);
        Assert.Same(route, stack.Top.Route);
        Assert.Same(metadata, stack.Top.Metadata);
    }

    // Whatever the window shows is replaced by the declared shape: what was pushed there, and its modals. The root is
    // the route asked for here, so it carries the metadata, under the id the settings screen had in that window: it
    // is the same occurrence.
    [Fact]
    public void AModelCanMakeTheCanonicalStateWhateverTheWindowShows()
    {
        INavigationModel model = new ShopModel();
        var current = new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "root",
                    [
                        new RouteEntry("main:settings", new SettingsRoute()),
                        new RouteEntry("old", new ProductRoute("1")),
                    ]),
                [new ModalNode("search-modal", new RouteEntry("search", new SearchRoute()))]),
        ]);

        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState state = model.CreateCanonicalState(current, new SettingsRoute(), metadata, windowId: null);

        WindowNode window = Assert.Single(state.Windows);
        Assert.Empty(window.Modals);
        RouteEntry root = Assert.Single(((StackNode)window.Root!).Entries);
        Assert.Equal(new SettingsRoute(), root.Route);
        Assert.Same(metadata, root.Metadata);
        Assert.Equal("main:settings", root.Id);
        Assert.Equal(2, ((StackNode)current.ActiveWindow!.Root!).Entries.Count);
    }

    // The state is the whole state: the window the request names is the one that changes, and becomes the active
    // one, and the others are kept. The settings screen that window showed as its root is carried over, the same
    // entry, and each window has its own.
    [Fact]
    public void AModelCanShowTheRouteInTheWindowNamedAndKeepTheOthers()
    {
        INavigationModel model = new ShopModel();
        NavigationState current = TwoWindows();

        NavigationState state = model.CreateCanonicalState(
            current, new ProductRoute("42"), RouteMetadata.Empty, windowId: "second");

        Assert.Equal(2, state.Windows.Count);
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal("second", state.ActiveWindowId);
        var stack = Assert.IsType<StackNode>(state.ActiveWindow!.Root);
        Assert.Equal(new ProductRoute("42"), stack.Top.Route);
        Assert.Same(((StackNode)current.Windows[1].Root!).Entries[0], stack.Entries[0]);
        Assert.NotEqual(((StackNode)state.Windows[0].Root!).Entries[0].Id, stack.Entries[0].Id);
    }

    // An entry's id says which occurrence of its route it is. Where the window shows something that is not this
    // model's, nothing of it is carried over, and no entry is made under an id that was there, whatever the id was.
    [Fact]
    public void AModelCanMakeEveryEntryUnderANewIdWhereTheWindowShowsWhatIsNotItsOwn()
    {
        INavigationModel model = new ShopModel();
        NavigationState current = SearchStack();

        NavigationState state = model.CreateCanonicalState(
            current, new ProductRoute("42"), RouteMetadata.Empty, windowId: null);

        var stack = (StackNode)Assert.Single(state.Windows).Root!;
        Assert.Equal(new SettingsRoute(), stack.Entries[0].Route);
        Assert.Equal(new ProductRoute("42"), stack.Entries[1].Route);
        Assert.DoesNotContain(stack.Entries, entry => entry.Id is "main:settings" or "detail");
    }

    // With no window named, the route is shown in the active window, which need not be the first.
    [Fact]
    public void AModelCanShowTheRouteInTheActiveWindowWhenNoneIsNamed()
    {
        INavigationModel model = new ShopModel();
        NavigationState current = TwoWindows().WithActiveWindow("second");

        NavigationState state = model.CreateCanonicalState(
            current, new ProductRoute("42"), RouteMetadata.Empty, windowId: null);

        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Equal("second", state.ActiveWindowId);
        Assert.Equal(new ProductRoute("42"), ((StackNode)state.ActiveWindow!.Root!).Top.Route);
    }

    // The window id can name no window of the current state. What to do then is the model's to decide: this one
    // adds the window, which is then the active one.
    [Fact]
    public void AModelCanDecideWhatAWindowIdThatNamesNoWindowMeans()
    {
        INavigationModel model = new ShopModel();
        NavigationState current = TwoWindows();

        NavigationState state = model.CreateCanonicalState(
            current, new SettingsRoute(), RouteMetadata.Empty, windowId: "third");

        Assert.Equal(3, state.Windows.Count);
        Assert.Same(current.Windows[0], state.Windows[0]);
        Assert.Same(current.Windows[1], state.Windows[1]);
        Assert.Equal("third", state.Windows[2].Id);
        Assert.Equal("third", state.ActiveWindowId);
    }

    // A push adds the route to where the app is, in the active window. The entries that were there are carried
    // over, the same entries, and the current state is left as it was.
    [Fact]
    public void AModelCanPushTheRouteWithItsMetadata()
    {
        INavigationModel model = new ShopModel();
        NavigationState current = Home();
        ProductRoute route = new("42");
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState? state = model.TryCreateContextualState(current, route, metadata, ContextualChange.Push);

        Assert.NotNull(state);
        var stack = Assert.IsType<StackNode>(state.ActiveWindow!.Root);
        Assert.Equal(2, stack.Entries.Count);
        Assert.Same(((StackNode)current.ActiveWindow!.Root!).Entries[0], stack.Entries[0]);
        Assert.Same(route, stack.Top.Route);
        Assert.Same(metadata, stack.Top.Metadata);
        Assert.Single(((StackNode)current.ActiveWindow!.Root!).Entries);
    }

    // A model chooses the id of each entry it adds, and one no other entry of the state has.
    [Fact]
    public void AModelCanShowTheSameRouteTwiceUnderTwoIds()
    {
        INavigationModel model = new ShopModel();
        ProductRoute route = new("42");

        NavigationState first = model.TryCreateContextualState(
            Home(), route, RouteMetadata.Empty, ContextualChange.Push)!;
        NavigationState second = model.TryCreateContextualState(
            first, route, RouteMetadata.Empty, ContextualChange.Push)!;

        var stack = (StackNode)second.ActiveWindow!.Root!;
        Assert.Equal(3, stack.Entries.Count);
        Assert.Equal(route, stack.Entries[1].Route);
        Assert.Equal(route, stack.Entries[2].Route);
        Assert.NotEqual(stack.Entries[1].Id, stack.Entries[2].Id);
        Assert.Same(((StackNode)first.ActiveWindow!.Root!).Entries[1], stack.Entries[1]);
    }

    // The entry under the top is carried over, the same entry, and the new top carries the metadata.
    [Fact]
    public void AModelCanPutTheRouteInPlaceOfWhatIsOnTop()
    {
        INavigationModel model = new ShopModel();
        NavigationState pushed = model.TryCreateContextualState(
            Home(), new ProductRoute("1"), RouteMetadata.Empty, ContextualChange.Push)!;
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState? state = model.TryCreateContextualState(
            pushed, new ProductRoute("2"), metadata, ContextualChange.ReplaceTop);

        Assert.NotNull(state);
        var stack = (StackNode)state.ActiveWindow!.Root!;
        Assert.Equal(2, stack.Entries.Count);
        Assert.Same(((StackNode)pushed.ActiveWindow!.Root!).Entries[0], stack.Entries[0]);
        Assert.Equal(new ProductRoute("2"), stack.Top.Route);
        Assert.Same(metadata, stack.Top.Metadata);
        Assert.Equal("main", state.ActiveWindowId);
    }

    // A model that cannot make the change from the current state returns null and does not throw: this one never
    // puts a product in place of its root, has nothing to add to in a state with no window, changes no window that
    // shows a modal, does not know a shape another model made, be it a branch host, a stack whose root is not its
    // own or a stack with something else than products over its root, and does not show its root over a product.
    [Fact]
    public void AModelCanDeclineAChangeItCannotMake()
    {
        INavigationModel model = new ShopModel();
        ProductRoute route = new("42");
        var tabs = new NavigationState(
        [
            new WindowNode(
                "main",
                new BranchHostNode(
                    "tabs",
                    [new NavigationBranch("one", new StackNode("one", [new RouteEntry("a", new SearchRoute())]))],
                    "one")),
        ]);
        NavigationState underAModal = Home().WithWindow(
            Home().ActiveWindow!.PushModal(new ModalNode("search-modal", new RouteEntry("search", new SearchRoute()))));

        Assert.Null(model.TryCreateContextualState(Home(), route, RouteMetadata.Empty, ContextualChange.ReplaceTop));
        Assert.Null(
            model.TryCreateContextualState(NavigationState.Empty, route, RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(model.TryCreateContextualState(underAModal, route, RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(model.TryCreateContextualState(tabs, route, RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(SearchStack(), route, RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(SearchStack(), route, RouteMetadata.Empty, ContextualChange.ReplaceTop));
        NavigationState searchOverSettings = Home().WithWindow(
            Home().ActiveWindow!.WithRoot(
                ((StackNode)Home().ActiveWindow!.Root!).Push(new RouteEntry("search", new SearchRoute()))));
        Assert.Null(
            model.TryCreateContextualState(searchOverSettings, route, RouteMetadata.Empty, ContextualChange.Push));
        Assert.Null(
            model.TryCreateContextualState(
                searchOverSettings, route, RouteMetadata.Empty, ContextualChange.ReplaceTop));
        Assert.Null(
            model.TryCreateContextualState(
                underAModal, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push));
        NavigationState overAProduct = model.TryCreateContextualState(
            Home(), route, RouteMetadata.Empty, ContextualChange.Push)!;
        Assert.Null(
            model.TryCreateContextualState(
                overAProduct, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push));
    }

    // What a contextual change does to the entries that are there is the model's to decide. This one does not push
    // its root: asked to push it where it is on top, it adds nothing. The entry that shows the route still carries the
    // metadata given, under the id it had.
    [Fact]
    public void AModelCanGoBackToAnEntryThatIsThereAndGiveItTheMetadata()
    {
        INavigationModel model = new ShopModel();
        NavigationState current = Home();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");

        NavigationState? same = model.TryCreateContextualState(
            current, new SettingsRoute(), RouteMetadata.Empty, ContextualChange.Push);
        NavigationState? changed = model.TryCreateContextualState(
            current, new SettingsRoute(), metadata, ContextualChange.Push);

        Assert.Equal(current, same);
        RouteEntry root = Assert.Single(((StackNode)changed!.ActiveWindow!.Root!).Entries);
        Assert.Equal("main:settings", root.Id);
        Assert.Same(metadata, root.Metadata);
    }

    // A planner asks a model only for a route it maps. A model that is asked for another throws.
    [Fact]
    public void AModelCanRefuseARouteItDoesNotMapByThrowing()
    {
        INavigationModel model = new ShopModel();

        Assert.Throws<NotSupportedException>(
            () => model.CreateCanonicalState(Home(), new SearchRoute(), RouteMetadata.Empty, windowId: null));
        Assert.Throws<NotSupportedException>(
            () => model.TryCreateContextualState(
                Home(), new SearchRoute(), RouteMetadata.Empty, ContextualChange.Push));
    }

    // The numbers of the changes are fixed once released, and Push is the default value.
    [Fact]
    public void TheChangesHaveFixedNumbers()
    {
        Assert.Equal(0, (int)ContextualChange.Push);
        Assert.Equal(1, (int)ContextualChange.ReplaceTop);
        Assert.Equal(ContextualChange.Push, default(ContextualChange));
        Assert.Equal(2, Enum.GetValues<ContextualChange>().Length);
    }

    // The state of an app that shows its settings screen as the root of its one window.
    private static NavigationState Home()
    {
        return new NavigationState(
            [new WindowNode("main", new StackNode("root", [new RouteEntry("main:settings", new SettingsRoute())]))]);
    }

    // A state that something else made: a stack whose root is not the settings screen, although its id reads as if
    // it were.
    private static NavigationState SearchStack()
    {
        return new NavigationState(
        [
            new WindowNode(
                "main",
                new StackNode(
                    "root",
                    [
                        new RouteEntry("main:settings", new SearchRoute()),
                        new RouteEntry("detail", new SearchRoute()),
                    ])),
        ]);
    }

    private static NavigationState TwoWindows()
    {
        return Home().AddWindow(
            new WindowNode("second", new StackNode("root", [new RouteEntry("second:settings", new SettingsRoute())])));
    }

    // A route the model below does not map.
    private sealed record SearchRoute : AppRoute;

    // A model written by hand, for windows that each hold one stack whose root is the settings screen, with products
    // over it. It holds nothing, reads only what it is given, changes nothing, and returns the whole state.
    private sealed class ShopModel : INavigationModel
    {
        public bool Maps(AppRoute route)
        {
            return route is SettingsRoute or ProductRoute;
        }

        public NavigationState CreateCanonicalState(
            NavigationState currentState,
            AppRoute route,
            RouteMetadata metadata,
            string? windowId)
        {
            // The window the request names. With none named it is the active one, or a window of its own where the
            // state has no window.
            string id = windowId ?? currentState.ActiveWindowId ?? "main";
            WindowNode? shown = currentState.FindWindow(id);

            // Where the window shows a stack of this model's shape, its root is carried over, under its id: it is
            // the same settings screen. Otherwise one is made, under an id of its own, as every product is.
            RouteEntry root = shown is { Root: StackNode stack } && IsShopStack(stack)
                ? stack.Entries[0]
                : new RouteEntry($"settings-{Guid.NewGuid():N}", new SettingsRoute());

            List<RouteEntry> entries = route switch
            {
                SettingsRoute => [root.WithMetadata(metadata)],
                ProductRoute => [root, new RouteEntry($"product-{Guid.NewGuid():N}", route, metadata)],
                _ => throw new NotSupportedException("This model does not map the route."),
            };

            // The window is made anew, so whatever else it showed is gone, its modals included. The other windows are
            // kept, and the window the route is shown in is the active one.
            WindowNode window = new(id, new StackNode("root", entries));
            NavigationState state = shown is null ? currentState.AddWindow(window) : currentState.WithWindow(window);
            return state.WithActiveWindow(id);
        }

        public NavigationState? TryCreateContextualState(
            NavigationState currentState,
            AppRoute route,
            RouteMetadata metadata,
            ContextualChange change)
        {
            if (!Maps(route))
                throw new NotSupportedException("This model does not map the route.");

            // Where the app is, is the active window. This model changes only a stack of its own shape, with no
            // modal over it. A stack of another shape is not its to change.
            if (currentState.ActiveWindow is not { Root: StackNode stack, Modals.Count: 0 } window ||
                !IsShopStack(stack))
            {
                return null;
            }

            // The settings screen is not pushed. Asked for where it is on top, its entry stays, under its id, and
            // is given the metadata that came with the route. Asked for over a product, the model declines.
            if (route is SettingsRoute)
            {
                if (stack.Top.Route is not SettingsRoute)
                    return null;

                RouteEntry settings = stack.Top.WithMetadata(metadata);
                return currentState.WithWindow(
                    window.WithRoot(stack.WithEntries([.. stack.Entries.SkipLast(1), settings])));
            }

            // An id of its own for each entry, so that the same product can be shown twice.
            RouteEntry entry = new($"product-{Guid.NewGuid():N}", route, metadata);
            StackNode? changed = change switch
            {
                ContextualChange.Push => stack.Push(entry),
                ContextualChange.ReplaceTop when stack.Entries.Count > 1 => stack.Pop().Push(entry),
                _ => null,
            };

            return changed is null ? null : currentState.WithWindow(window.WithRoot(changed));
        }

        // The shape this model declares: the settings screen as the root, and nothing but products over it.
        private static bool IsShopStack(StackNode stack)
        {
            return stack.Entries[0].Route is SettingsRoute &&
                stack.Entries.Skip(1).All(entry => entry.Route is ProductRoute);
        }
    }
}
