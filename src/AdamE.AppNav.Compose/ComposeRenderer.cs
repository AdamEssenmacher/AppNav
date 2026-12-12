using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Presenters;
using AdamE.AppNav.State;
using Android.Views;
using AndroidX.Activity;

namespace AdamE.AppNav.Compose;

internal sealed class ComposeRenderer<TModel>(
    ComponentActivity activity,
    Func<RouteEntry, TModel, View> mount,
    Action<ComposeSurface<NavigationSurfaceFrame>.Observation> back) : IScreenRenderer<TModel, View>, IDisposable where TModel : class
{
    private readonly ComposeSurface<NavigationSurfaceFrame> _surface = new(activity, back);

    public View Mount(RouteEntry entry, TModel model) => mount(entry, model);

    public NavigationSurfaceSnapshot? Read() => _surface.Visible is { } visible
        ? new NavigationSurfaceSnapshot(visible.Frame, visible.Stack, visible.ModalId)
        : null;

    public INavigationSurfaceTransaction Prepare(
        NavigationSurfaceFrame frame,
        NavigationPlan plan,
        NavigationTopologyMatch? target,
        IReadOnlyDictionary<string, View> screens) =>
        _surface.Prepare(frame, target is null ? [] : [.. target.Stack.Entries.Select(entry => entry.Id)],
            target?.Modal?.RouteEntry.Id, screens);

    public void Dispose() => _surface.Dispose();
}
