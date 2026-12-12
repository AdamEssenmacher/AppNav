using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using AdamE.AppNav;
using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.State;

var assemblyPath = typeof(AppRoute).Assembly.Location;
using var pe = new PEReader(File.OpenRead(assemblyPath));
if (!HasMatchingSymbols(() => File.OpenRead(args[0])))
    throw new InvalidDataException("The packaged symbols do not match the loaded core assembly.");

// A valid PDB for a different assembly and a truncated portable PDB must both fail the same check.
if (HasMatchingSymbols(() => File.OpenRead(Path.ChangeExtension(typeof(Order).Assembly.Location, ".pdb"))) ||
    HasMatchingSymbols(() => new MemoryStream("BSJB"u8.ToArray())))
    throw new InvalidOperationException("The symbol check accepted unrelated or incomplete symbols.");

bool HasMatchingSymbols(Func<Stream> openPdb)
{
    try
    {
        if (!pe.TryOpenAssociatedPortablePdb(assemblyPath, _ => openPdb(), out var provider, out _) || provider is null)
            return false;

        using (provider)
            return provider.GetMetadataReader().Documents.Count > 0;
    }
    catch (BadImageFormatException)
    {
        return false;
    }
}

var routes = new RouteTableBuilder()
    .Map("/orders/{id:int}", c => new Order(c.Path<int>("id")), format => format.Path("id", r => r.Id))
    .Build();
var model = new StackNavigationModelBuilder("main", "catalog")
    .Map<Order>(order => $"order/{order.Id}")
    .Build();
var presenter = new MemoryPresenter();
await using var router = RouterNavigatorFactory.Create(routes, new NavigationModelPlanner(model), presenter);

var uri = new Uri("/orders/42", UriKind.Relative);
var result = await router.NavigateAsync(RouterNavigationRequest.FromUri(uri, NavigationRequestSource.AppLink));
if (result.ResolvedRoute is not Order { Id: 42 } order || routes.Format(order) != uri.OriginalString ||
    !ReferenceEquals(presenter.Shown, router.CurrentState) || router.CurrentState.ActiveWindowId != "main")
    throw new InvalidOperationException("The order link did not round-trip and commit to the presenter.");

sealed record Order(int Id) : AppRoute;

sealed class MemoryPresenter : INavigationPresenter
{
    public NavigationState? Shown { get; private set; }

    public event EventHandler<NavigationReconciliationRequestedEventArgs>? ReconciliationRequested
    {
        add { }
        remove { }
    }

    public ValueTask ApplyAsync(NavigationPlan plan, NavigationPresentationContext context,
        CancellationToken cancellationToken = default)
    {
        Shown = plan.TargetState;
        return ValueTask.CompletedTask;
    }
}
