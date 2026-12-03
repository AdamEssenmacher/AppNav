using AdamE.AppNav.Planning;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Tests.Planning;

public sealed class NavigationModelPlannerTests
{
    private const string Secret = "secret-7f3a";

    private const string PushedReason = "Contextual push";

    private const string ReplacedReason = "Contextual replacement";

    private const string CanonicalReason = "Canonical state";

    private const string OtherWindowReason =
        "Canonical state, because the request names a window that is not the active one";

    private const string DeclinedReason = "Canonical state, because the model declined the contextual change";

    private static readonly DateTimeOffset Noon = new(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteMetadataKey<string> Medium = new("medium");

    // A planner keeps its models in the order given, a model that is given twice at both places. It copies the
    // array it is given, and does not hand out the array it keeps.
    [Fact]
    public void APlannerKeepsItsModelsInTheOrderGiven()
    {
        var first = new RecordingModel();
        var second = new RecordingModel();
        INavigationModel[] given = [first, second, first];

        var planner = new NavigationModelPlanner(given);
        given[0] = second;
        var separately = new NavigationModelPlanner(second, first);

        Assert.Equal([first, second, first], planner.Models);
        Assert.Equal([second, first], separately.Models);
        Assert.False(planner.Models is INavigationModel[]);
        Assert.False(planner.Models is IList<INavigationModel>);
    }

    // The message for a model that is null gives the position of the first.
    [Fact]
    public void APlannerNeedsModelsOfWhichNoneIsNull()
    {
        var model = new RecordingModel();

        ArgumentNullException none = Assert.Throws<ArgumentNullException>(
            () => new NavigationModelPlanner((INavigationModel[])null!));
        ArgumentException empty = Assert.Throws<ArgumentException>(() => new NavigationModelPlanner());
        ArgumentException missing = Assert.Throws<ArgumentException>(
            () => new NavigationModelPlanner(model, null!, null!));
        ArgumentException only = Assert.Throws<ArgumentException>(
            () => new NavigationModelPlanner((INavigationModel)null!));

        Assert.Equal("models", none.ParamName);
        Assert.Equal("models", empty.ParamName);
        Assert.StartsWith(
            "A planner needs at least one navigation model: with none it could plan no route.",
            empty.Message,
            StringComparison.Ordinal);
        Assert.Equal("models", missing.ParamName);
        Assert.StartsWith("The navigation model at position 1 is null.", missing.Message, StringComparison.Ordinal);
        Assert.StartsWith("The navigation model at position 0 is null.", only.Message, StringComparison.Ordinal);
    }

    // A model that is itself a collection of models is one model of the planner, and is the one that is asked.
    [Fact]
    public async Task AModelThatIsACollectionOfModelsIsOneModel()
    {
        var composite = new CompositeModel();
        var planner = new NavigationModelPlanner(composite);

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.Canonical), TestContext.Current.CancellationToken);

        Assert.Same(composite, Assert.Single(planner.Models));
        Assert.Same(composite.Canonical, plan.TargetState);
    }

    // The model that plans a route is the first that maps it. The models before it are asked whether they map it,
    // and those after it are not asked at all.
    [Fact]
    public async Task TheFirstModelThatMapsTheRouteIsTheOneThatIsAsked()
    {
        var not = new RecordingModel { MapsRoute = _ => false };
        var first = new RecordingModel();
        var second = new RecordingModel();
        var planner = new NavigationModelPlanner(not, first, second);
        ItemRoute route = new("1");

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(route, RouterNavigationDisposition.Canonical), TestContext.Current.CancellationToken);

        Assert.Same(first.Canonical, plan.TargetState);
        Assert.Equal(["Maps"], not.Calls);
        Assert.Equal(["Maps", "Canonical"], first.Calls);
        Assert.Empty(second.Calls);
        Assert.Same(route, first.Route);
        Assert.Same(route, not.Asked);
        Assert.Same(route, first.Asked);
    }

    // A route that no model maps cannot be planned. The message names the type of the route and no value of it.
    [Fact]
    public async Task ARouteThatNoModelMapsIsRefused()
    {
        var planner = new NavigationModelPlanner(
            new RecordingModel { MapsRoute = _ => false }, new RecordingModel { MapsRoute = _ => false });

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await planner.CreatePlanAsync(
                Context(new ItemRoute(Secret), RouterNavigationDisposition.Contextual),
                TestContext.Current.CancellationToken));

        Assert.Equal(
            "No navigation model of this planner maps the route type 'NavigationModelPlannerTests.ItemRoute'. Map " +
            "it on one of the models the planner is given.",
            exception.Message);
    }

    // A request that asks for the canonical state is given it: the model is asked with the current state, the route
    // and the metadata of the context and the window id of the request, and is not asked for a contextual state.
    [Theory]
    [InlineData(null)]
    [InlineData("second")]
    public async Task ACanonicalRequestIsGivenTheCanonicalState(string? windowId)
    {
        var model = new RecordingModel();
        var planner = new NavigationModelPlanner(model);
        NavigationState current = Home();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        ItemRoute route = new("1");

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(route, RouterNavigationDisposition.Canonical, current, windowId: windowId, metadata: metadata),
            TestContext.Current.CancellationToken);

        Assert.Equal(["Maps", "Canonical"], model.Calls);
        Assert.Same(current, model.State);
        Assert.Same(route, model.Route);
        Assert.Same(metadata, model.Metadata);
        Assert.Equal(windowId, model.WindowId);
        Assert.Same(model.Canonical, plan.TargetState);
        Assert.Equal(NavigationPlanKind.Navigate, plan.Kind);
        Assert.False(plan.ContextualFallback);
        Assert.Equal(CanonicalReason, plan.Reason);
    }

    // A contextual request asks the model for a push, and a request to replace the current one for a replacement.
    // The state the model returns is the plan's, and the model is not asked for the canonical state.
    [Theory]
    [InlineData(RouterNavigationDisposition.Contextual, ContextualChange.Push, PushedReason)]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, ContextualChange.ReplaceTop, ReplacedReason)]
    public async Task AContextualRequestIsGivenTheContextualStateOfItsChange(
        RouterNavigationDisposition disposition, ContextualChange change, string reason)
    {
        var model = new RecordingModel { Contextual = Other() };
        var planner = new NavigationModelPlanner(model);
        NavigationState current = Home();
        RouteMetadata metadata = RouteMetadata.Empty.With(Campaign, "spring");
        ItemRoute route = new("1");

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(route, disposition, current, metadata: metadata), TestContext.Current.CancellationToken);

        Assert.Equal(["Maps", "Contextual"], model.Calls);
        Assert.Same(current, model.State);
        Assert.Same(route, model.Route);
        Assert.Same(metadata, model.Metadata);
        Assert.Equal(change, model.Change);
        Assert.Same(model.Contextual, plan.TargetState);
        Assert.Equal(NavigationPlanKind.Navigate, plan.Kind);
        Assert.False(plan.ContextualFallback);
        Assert.Equal(reason, plan.Reason);
    }

    // Where the model declines a contextual change, the planner falls back: it asks the model for the canonical
    // state, with the window id of the request, and the plan says that it is a fallback.
    [Theory]
    [InlineData(RouterNavigationDisposition.Contextual, null)]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, null)]
    [InlineData(RouterNavigationDisposition.Contextual, "main")]
    public async Task AContextualRequestThatTheModelDeclinesFallsBackToTheCanonicalState(
        RouterNavigationDisposition disposition, string? windowId)
    {
        var model = new RecordingModel();
        var planner = new NavigationModelPlanner(model);

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(new ItemRoute("1"), disposition, Home(), windowId: windowId),
            TestContext.Current.CancellationToken);

        Assert.Equal(["Maps", "Contextual", "Canonical"], model.Calls);
        Assert.Equal(windowId, model.WindowId);
        Assert.Same(model.Canonical, plan.TargetState);
        Assert.True(plan.ContextualFallback);
        Assert.Equal(DeclinedReason, plan.Reason);
    }

    // A contextual state is made in the active window. A request that names another window, a window the state does
    // not have, or any window where the state has none, cannot be carried out contextually: the model is not asked
    // for a contextual state, and the plan is a fallback. Window ids are compared ordinally and case-sensitively.
    // That holds for each request that asks for a contextual state: a push, a replacement, and an Auto from inside
    // the app.
    [Theory]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, "second", false)]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, "third", false)]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, "MAIN", false)]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, "main", true)]
    [InlineData(RouterNavigationDisposition.Contextual, "second", false)]
    [InlineData(RouterNavigationDisposition.Contextual, "MAIN", false)]
    [InlineData(RouterNavigationDisposition.Contextual, "main", true)]
    [InlineData(RouterNavigationDisposition.Auto, "second", false)]
    [InlineData(RouterNavigationDisposition.Auto, "third", false)]
    [InlineData(RouterNavigationDisposition.Auto, "main", true)]
    public async Task AContextualRequestForAWindowThatIsNotTheActiveOneFallsBack(
        RouterNavigationDisposition disposition, string windowId, bool noWindow)
    {
        var model = new RecordingModel { Contextual = Other() };
        var planner = new NavigationModelPlanner(model);
        NavigationState current = noWindow ? NavigationState.Empty : Home().AddWindow(Window("second"));

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(new ItemRoute("1"), disposition, current, windowId: windowId),
            TestContext.Current.CancellationToken);

        Assert.Equal(["Maps", "Canonical"], model.Calls);
        Assert.Equal(windowId, model.WindowId);
        Assert.Same(model.Canonical, plan.TargetState);
        Assert.True(plan.ContextualFallback);
        Assert.Equal(OtherWindowReason, plan.Reason);
    }

    // A request that names the active window, or none, is carried out contextually, also where the state has no
    // window and none is named: the model is asked, and it is the model that declines.
    [Theory]
    [InlineData("main", false)]
    [InlineData(null, false)]
    [InlineData(null, true)]
    public async Task AContextualRequestForTheActiveWindowIsAskedOfTheModel(string? windowId, bool noWindow)
    {
        var model = new RecordingModel { Contextual = Other() };
        var planner = new NavigationModelPlanner(model);
        NavigationState current = noWindow ? NavigationState.Empty : Home().AddWindow(Window("second"));

        NavigationPlan plan = await planner.CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.Contextual, current, windowId: windowId),
            TestContext.Current.CancellationToken);

        Assert.Equal(["Maps", "Contextual"], model.Calls);
        Assert.Same(model.Contextual, plan.TargetState);
        Assert.False(plan.ContextualFallback);
    }

    // A request with Auto is taken by its source: as contextual from inside the app, and as canonical from outside.
    [Theory]
    [InlineData(NavigationRequestSource.InAppCommand, true)]
    [InlineData(NavigationRequestSource.Test, true)]
    [InlineData(NavigationRequestSource.Unknown, false)]
    [InlineData(NavigationRequestSource.AppLink, false)]
    [InlineData(NavigationRequestSource.Push, false)]
    [InlineData(NavigationRequestSource.QrCode, false)]
    public async Task AnAutoRequestIsTakenByItsSource(NavigationRequestSource source, bool contextual)
    {
        var model = new RecordingModel { Contextual = Other() };
        var declining = new RecordingModel();

        NavigationPlan plan = await new NavigationModelPlanner(model).CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.Auto, source: source),
            TestContext.Current.CancellationToken);
        NavigationPlan declined = await new NavigationModelPlanner(declining).CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.Auto, source: source),
            TestContext.Current.CancellationToken);

        Assert.Equal(contextual ? ["Maps", "Contextual"] : ["Maps", "Canonical"], model.Calls);
        Assert.Equal(contextual ? ContextualChange.Push : null, model.Change);
        Assert.Equal(contextual ? PushedReason : CanonicalReason, plan.Reason);
        Assert.False(plan.ContextualFallback);
        Assert.Equal(contextual, declined.ContextualFallback);
        Assert.Equal(contextual ? DeclinedReason : CanonicalReason, declined.Reason);
    }

    // The source does not change a disposition that a request names: each means the same from any source, the
    // sources of the requests a router makes itself included.
    [Theory]
    [InlineData(NavigationRequestSource.AppLink)]
    [InlineData(NavigationRequestSource.Unknown)]
    [InlineData(NavigationRequestSource.HostBack)]
    [InlineData(NavigationRequestSource.HostReconciliation)]
    [InlineData(NavigationRequestSource.InAppCommand)]
    public async Task ADispositionThatIsNamedMeansTheSameFromAnySource(NavigationRequestSource source)
    {
        var contextual = new RecordingModel { Contextual = Other() };
        var replacing = new RecordingModel { Contextual = Other() };
        var canonical = new RecordingModel { Contextual = Other() };

        await new NavigationModelPlanner(contextual).CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.Contextual, source: source),
            TestContext.Current.CancellationToken);
        await new NavigationModelPlanner(replacing).CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.ReplaceCurrent, source: source),
            TestContext.Current.CancellationToken);
        await new NavigationModelPlanner(canonical).CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.Canonical, source: source),
            TestContext.Current.CancellationToken);

        Assert.Equal(ContextualChange.Push, contextual.Change);
        Assert.Equal(ContextualChange.ReplaceTop, replacing.Change);
        Assert.Equal(["Maps", "Canonical"], canonical.Calls);
    }

    // The requests a router makes itself are not planned from a disposition, so one with Auto cannot be planned. The
    // model is asked whether it maps the route, and for no state.
    [Theory]
    [InlineData(NavigationRequestSource.HostReconciliation)]
    [InlineData(NavigationRequestSource.HostBack)]
    public async Task AnAutoRequestThatARouterMakesItselfIsRefused(NavigationRequestSource source)
    {
        var model = new RecordingModel { Contextual = Other() };
        var planner = new NavigationModelPlanner(model);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await planner.CreatePlanAsync(
                Context(new ItemRoute("1"), RouterNavigationDisposition.Auto, source: source),
                TestContext.Current.CancellationToken));

        Assert.Equal(
            "A request that a router makes itself, for a reconciliation or a host Back, is not planned from a " +
            "disposition: this planner cannot take its disposition Auto as one.",
            exception.Message);
        Assert.Equal(["Maps"], model.Calls);
    }

    // The destination is the context's: for a request made for a URI, whose own route is null, the model is asked
    // whether it maps the route of the context, and is given that route and the metadata of the context, which has
    // what the link carried as well, for a contextual state and for the canonical state.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheDestinationIsReadFromTheContextAndNotFromTheRequest(bool declines)
    {
        var model = new RecordingModel { Contextual = declines ? null : Other() };
        var planner = new NavigationModelPlanner(model);
        RouteMetadata carried = RouteMetadata.Empty.With(Campaign, "spring");
        RouteMetadata read = carried.With(Medium, "email");
        RouterNavigationRequest request = RouterNavigationRequest.FromUri(
            new Uri("https://example.test/items/1"),
            NavigationRequestSource.AppLink,
            carried,
            RouterNavigationDisposition.Contextual,
            timestamp: Noon);
        ItemRoute route = new("1");

        await planner.CreatePlanAsync(
            new NavigationPlanningContext(request, route, read, Home(), "operation-1"),
            TestContext.Current.CancellationToken);

        Assert.Null(request.Route);
        Assert.Equal(declines ? ["Maps", "Contextual", "Canonical"] : ["Maps", "Contextual"], model.Calls);
        Assert.Same(route, model.Asked);
        Assert.Same(route, model.Route);
        Assert.Same(read, model.Metadata);
    }

    // The context is checked first, then the token, before a model is asked anything.
    [Fact]
    public async Task ACancelledTokenStopsThePlannerBeforeAModelIsAsked()
    {
        var model = new RecordingModel();
        var planner = new NavigationModelPlanner(model);
        var cancelled = new CancellationToken(canceled: true);

        ArgumentNullException none = await Assert.ThrowsAsync<ArgumentNullException>(
            async () => await planner.CreatePlanAsync(null!, cancelled));
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await planner.CreatePlanAsync(
                Context(new ItemRoute("1"), RouterNavigationDisposition.Canonical), cancelled));

        Assert.Equal("context", none.ParamName);
        Assert.Equal(cancelled, exception.CancellationToken);
        Assert.Empty(model.Calls);
    }

    // The planner throws from the call: it does not return a task that carries the exception.
    [Fact]
    public void AnExceptionOfThePlannerIsThrownByTheCall()
    {
        var planner = new NavigationModelPlanner(new RecordingModel { MapsRoute = _ => false });
        var cancelled = new CancellationToken(canceled: true);
        NavigationPlanningContext context = Context(new ItemRoute("1"), RouterNavigationDisposition.Canonical);

        Assert.Throws<ArgumentNullException>(() => { _ = planner.CreatePlanAsync(null!, CancellationToken.None); });
        Assert.Throws<OperationCanceledException>(() => { _ = planner.CreatePlanAsync(context, cancelled); });
        Assert.Throws<InvalidOperationException>(
            () => { _ = planner.CreatePlanAsync(context, CancellationToken.None); });
    }

    // Whether a model maps the route is found before the disposition is read: a route that no model maps is
    // refused as that, also where its request could not be planned for another reason.
    [Fact]
    public async Task ARouteThatNoModelMapsIsRefusedBeforeItsDispositionIsRead()
    {
        var planner = new NavigationModelPlanner(new RecordingModel { MapsRoute = _ => false });

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await planner.CreatePlanAsync(
                Context(new ItemRoute("1"), RouterNavigationDisposition.Auto, source: NavigationRequestSource.HostBack),
                TestContext.Current.CancellationToken));

        Assert.StartsWith("No navigation model of this planner maps", exception.Message, StringComparison.Ordinal);
    }

    // The planner waits for nothing: the task it returns is complete.
    [Fact]
    public void TheTaskOfAPlanIsComplete()
    {
        var planner = new NavigationModelPlanner(new RecordingModel());

        ValueTask<NavigationPlan> task = planner.CreatePlanAsync(
            Context(new ItemRoute("1"), RouterNavigationDisposition.Canonical),
            TestContext.Current.CancellationToken);

        Assert.True(task.IsCompletedSuccessfully);
    }

    // An exception a model throws is not the planner's: it comes out unchanged.
    [Theory]
    [InlineData("Maps")]
    [InlineData("Contextual")]
    [InlineData("Canonical")]
    public async Task AnExceptionFromAModelComesOutUnchanged(string from)
    {
        var thrown = new InvalidTimeZoneException("model");
        var model = new RecordingModel { Throws = (from, thrown) };
        var planner = new NavigationModelPlanner(model);

        InvalidTimeZoneException exception = await Assert.ThrowsAsync<InvalidTimeZoneException>(
            async () => await planner.CreatePlanAsync(
                Context(new ItemRoute("1"), RouterNavigationDisposition.Contextual),
                TestContext.Current.CancellationToken));

        Assert.Same(thrown, exception);
    }

    // A model that returns no canonical state breaks its contract.
    [Theory]
    [InlineData(RouterNavigationDisposition.Canonical)]
    [InlineData(RouterNavigationDisposition.Contextual)]
    public async Task AModelThatReturnsNoCanonicalStateIsRefused(RouterNavigationDisposition disposition)
    {
        var planner = new NavigationModelPlanner(new RecordingModel { Canonical = null! });

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await planner.CreatePlanAsync(
                Context(new ItemRoute("1"), disposition), TestContext.Current.CancellationToken));

        Assert.Equal(
            "A navigation model returned no canonical state. A model that cannot make the canonical state of a " +
            "route it maps throws.",
            exception.Message);
    }

    // The planner with the models of the library: a stack model for the screens outside the tabs and a branch-host
    // model for the tabs. A button pushes, a link opens the declared shape, and a push that the model of the route
    // declines, since the window shows the other model's shape, falls back to the declared shape.
    [Fact]
    public async Task APlannerPlansFromTheModelsOfTheLibrary()
    {
        StackNavigationModel stack = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Map<ItemRoute>(item => $"item:{item.ItemId}", recipe => recipe.Under(_ => new HomeRoute()))
            .Build();
        BranchHostNavigationModel tabs = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("feed", _ => new FeedRoute())
            .Branch("profile", _ => new ProfileRoute())
            .Map<FeedRoute>("feed", _ => "feed")
            .Map<ProfileRoute>("profile", _ => "profile")
            .Map<PostRoute>("feed", post => $"post:{post.PostId}", recipe => recipe.Under(_ => new FeedRoute()))
            .Build();
        var planner = new NavigationModelPlanner(stack, tabs);

        NavigationPlan link = await planner.CreatePlanAsync(
            Context(
                new ItemRoute("1"),
                RouterNavigationDisposition.Auto,
                NavigationState.Empty,
                source: NavigationRequestSource.AppLink),
            TestContext.Current.CancellationToken);
        NavigationPlan button = await planner.CreatePlanAsync(
            Context(new ItemRoute("2"), RouterNavigationDisposition.Auto, link.TargetState),
            TestContext.Current.CancellationToken);
        NavigationPlan post = await planner.CreatePlanAsync(
            Context(new PostRoute("9"), RouterNavigationDisposition.Auto, button.TargetState),
            TestContext.Current.CancellationToken);
        NavigationPlan another = await planner.CreatePlanAsync(
            Context(new PostRoute("8"), RouterNavigationDisposition.ReplaceCurrent, post.TargetState),
            TestContext.Current.CancellationToken);

        Assert.False(link.ContextualFallback);
        Assert.Equal(["home", "item:1"], Ids(link.TargetState.ActiveWindow!.Root!));
        Assert.False(button.ContextualFallback);
        Assert.Equal(["home", "item:1", "item:2"], Ids(button.TargetState.ActiveWindow!.Root!));
        Assert.True(post.ContextualFallback);
        var host = Assert.IsType<BranchHostNode>(post.TargetState.ActiveWindow!.Root);
        Assert.Equal(["feed", "post:9"], Ids(host.SelectedBranch.Content));
        Assert.False(another.ContextualFallback);
        var replaced = (BranchHostNode)another.TargetState.ActiveWindow!.Root!;
        Assert.Equal(["feed", "post:8"], Ids(replaced.SelectedBranch.Content));
    }

    // From a state with no window the models of the library decline every contextual change, so the first
    // navigation of an app is a fallback where its request asks for a contextual state, and is not one where it asks
    // for the canonical state, from inside the app as from outside.
    [Theory]
    [InlineData(RouterNavigationDisposition.Auto, NavigationRequestSource.InAppCommand, true)]
    [InlineData(RouterNavigationDisposition.Contextual, NavigationRequestSource.AppLink, true)]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, NavigationRequestSource.InAppCommand, true)]
    [InlineData(RouterNavigationDisposition.Canonical, NavigationRequestSource.InAppCommand, false)]
    [InlineData(RouterNavigationDisposition.Auto, NavigationRequestSource.AppLink, false)]
    public async Task TheFirstNavigationIsAFallbackOnlyWhereItAsksForAContextualState(
        RouterNavigationDisposition disposition, NavigationRequestSource source, bool fallback)
    {
        StackNavigationModel stack = new StackNavigationModelBuilder("main", "main-stack")
            .Map<HomeRoute>(_ => "home")
            .Build();
        BranchHostNavigationModel tabs = new BranchHostNavigationModelBuilder("main", "tabs")
            .Branch("feed", _ => new FeedRoute())
            .Map<FeedRoute>("feed", _ => "feed")
            .Build();
        var planner = new NavigationModelPlanner(stack, tabs);

        NavigationPlan home = await planner.CreatePlanAsync(
            Context(new HomeRoute(), disposition, NavigationState.Empty, source: source),
            TestContext.Current.CancellationToken);
        NavigationPlan feed = await planner.CreatePlanAsync(
            Context(new FeedRoute(), disposition, NavigationState.Empty, source: source),
            TestContext.Current.CancellationToken);

        Assert.Equal(fallback, home.ContextualFallback);
        Assert.Equal(fallback, feed.ContextualFallback);
        Assert.Equal("main", home.TargetState.ActiveWindowId);
        Assert.Equal("main", feed.TargetState.ActiveWindowId);
    }

    private static IEnumerable<string> Ids(NavigationNode stack)
    {
        return ((StackNode)stack).Entries.Select(entry => entry.Id);
    }

    private static NavigationPlanningContext Context(
        AppRoute route,
        RouterNavigationDisposition disposition,
        NavigationState? current = null,
        string? windowId = null,
        RouteMetadata? metadata = null,
        NavigationRequestSource source = NavigationRequestSource.InAppCommand)
    {
        metadata ??= RouteMetadata.Empty;
        RouterNavigationRequest request = RouterNavigationRequest.FromRoute(
            route, source, metadata, disposition, windowId, timestamp: Noon);
        return new NavigationPlanningContext(request, route, metadata, current ?? Home(), "operation-1");
    }

    // A state whose one window, main, shows something no model here made.
    private static NavigationState Home()
    {
        return new NavigationState([Window("main")]);
    }

    private static NavigationState Other()
    {
        return new NavigationState([Window("other")]);
    }

    private static WindowNode Window(string id)
    {
        return new WindowNode(id, new StackNode("stack", [new RouteEntry($"{id}:help", new HelpRoute())]));
    }

    // A model that records what it is asked. It maps every route unless told otherwise, declines every contextual
    // change unless given a state to return, and returns one canonical state of its own.
    private sealed class RecordingModel : INavigationModel
    {
        public Func<AppRoute, bool> MapsRoute { get; init; } = _ => true;

        public NavigationState? Contextual { get; init; }

        public NavigationState Canonical { get; init; } = new([Window("canonical")]);

        public (string Method, Exception Exception)? Throws { get; init; }

        public List<string> Calls { get; } = [];

        public NavigationState? State { get; private set; }

        public AppRoute? Route { get; private set; }

        public AppRoute? Asked { get; private set; }

        public RouteMetadata? Metadata { get; private set; }

        public string? WindowId { get; private set; }

        public ContextualChange? Change { get; private set; }

        public bool Maps(AppRoute route)
        {
            Record("Maps");
            Asked = route;
            return MapsRoute(route);
        }

        public NavigationState CreateCanonicalState(
            NavigationState currentState, AppRoute route, RouteMetadata metadata, string? windowId)
        {
            Record("Canonical");
            (State, Route, Metadata, WindowId) = (currentState, route, metadata, windowId);
            return Canonical;
        }

        public NavigationState? TryCreateContextualState(
            NavigationState currentState, AppRoute route, RouteMetadata metadata, ContextualChange change)
        {
            Record("Contextual");
            (State, Route, Metadata, Change) = (currentState, route, metadata, change);
            return Contextual;
        }

        private void Record(string method)
        {
            Calls.Add(method);
            if (Throws is { } throws && throws.Method == method)
                throw throws.Exception;
        }
    }

    // A model that is also a collection of other models, none of which the planner is to take for its own.
    private sealed class CompositeModel : INavigationModel, IEnumerable<INavigationModel>
    {
        public NavigationState Canonical { get; } = new([Window("composite")]);

        public bool Maps(AppRoute route)
        {
            return true;
        }

        public NavigationState CreateCanonicalState(
            NavigationState currentState, AppRoute route, RouteMetadata metadata, string? windowId)
        {
            return Canonical;
        }

        public NavigationState? TryCreateContextualState(
            NavigationState currentState, AppRoute route, RouteMetadata metadata, ContextualChange change)
        {
            return null;
        }

        public IEnumerator<INavigationModel> GetEnumerator()
        {
            yield return new RecordingModel();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    private sealed record HomeRoute : AppRoute;

    private sealed record HelpRoute : AppRoute;

    private sealed record ItemRoute(string ItemId) : AppRoute;

    private sealed record FeedRoute : AppRoute;

    private sealed record ProfileRoute : AppRoute;

    private sealed record PostRoute(string PostId) : AppRoute;
}
