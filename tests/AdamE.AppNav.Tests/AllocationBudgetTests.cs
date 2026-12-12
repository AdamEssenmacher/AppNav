using AdamE.AppNav.Planning;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests;

public sealed class AllocationBudgetTests
{
    private static readonly RouteTable Routes = new RouteTableBuilder()
        .Map("/orders/{id:int}", c => new Order(c.Path<int>("id")), format => format.Path("id", r => r.Id))
        .Build();

    [Fact]
    public void MatchTypedPath()
    {
        OptimizedLibrary.Require();
        var uri = new Uri("/orders/42", UriKind.Relative);
        Assert.Equal(new Order(42), Routes.Match(uri).Route);

        Assert.InRange(AllocationMeasurement.LeastBytesPerCall(512, _ => Routes.Match(uri)), 0, 640);
    }

    [Fact]
    public void FormatTypedPath()
    {
        OptimizedLibrary.Require();
        var order = new Order(42);
        Assert.Equal("/orders/42", Routes.Format(order));

        Assert.InRange(AllocationMeasurement.LeastBytesPerCall(512, _ => Routes.Format(order)), 0, 512);
    }

    [Fact]
    public void BuildCanonicalStack()
    {
        OptimizedLibrary.Require();
        INavigationModel model = new StackNavigationModelBuilder("main", "catalog")
            .Map<Orders>(_ => "orders")
            .Map<Order>(order => $"order/{order.Id}", recipe => recipe.Under(_ => new Orders()))
            .Build();
        var route = new Order(42);
        NavigationState Build() => model.CreateCanonicalState(NavigationState.Empty, route, RouteMetadata.Empty, null);
        Assert.Equal("main", Build().ActiveWindowId);

        Assert.InRange(AllocationMeasurement.LeastBytesPerCall(512, _ => Build()), 0, 2176);
    }

    private sealed record Order(int Id) : AppRoute;

    private sealed record Orders : AppRoute;
}
