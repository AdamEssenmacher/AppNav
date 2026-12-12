using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed record Page(string Name) : AppRoute;

    private sealed class Planner(NavigationState destination) : IAppNavigationPlanner
    {
        public ValueTask<NavigationPlan> CreatePlanAsync(
            NavigationPlanningContext context,
            CancellationToken cancellationToken = default) => new(new NavigationPlan(destination));
    }

    private static NavigationState Stack(params string[] ids) =>
        new([new WindowNode("window", new StackNode("pages", ids.Select(id => new RouteEntry(id, new Page(id)))))]);

    private static NavigationState WithModal(NavigationState state, string id = "sheet") =>
        state.WithWindow(state.ActiveWindow!.PushModal(new ModalNode(id, new RouteEntry("modal", new Page(id)))));

    private static IRouterNavigator Router(
        INavigationPresenter presenter,
        NavigationState initial,
        NavigationState? destination = null) =>
        RouterNavigatorFactory.Create(
            new RouteTableBuilder().Build(),
            new Planner(destination ?? initial),
            presenter,
            new RouterNavigatorFactoryOptions { InitialState = initial });

    private static Task<NavigationResult> NavigateAsync(IRouterNavigator router, CancellationToken token) =>
        router.NavigateAsync(RouterNavigationRequest.FromRoute(new Page("next"), NavigationRequestSource.InAppCommand),
            token);
}
