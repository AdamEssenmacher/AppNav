using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Presenters;

/// <summary>Native operations for one surface. Every call runs on the UI dispatcher.</summary>
internal interface IScreenRenderer<in TModel, TScreen>
    where TModel : class
    where TScreen : class, IDisposable
{
    /// <summary>Reads the actual visible frame, including completed user changes.</summary>
    NavigationSurfaceSnapshot? Read();

    /// <summary>
    /// Creates a new artifact without showing it. Clean up partial work before throwing. The surface owns
    /// the result and disposes it on the UI thread after the renderer has finished using it.
    /// </summary>
    TScreen Mount(RouteEntry entry, TModel model);

    /// <summary>
    /// Stages the native transaction. A completed render or user gesture must have finished using outgoing
    /// artifacts, including any animations. Keep staged artifacts alive through rollback verification.
    /// Stop using them by the end of CompleteRollback, or before throwing if preparation fails.
    /// </summary>
    INavigationSurfaceTransaction Prepare(
        NavigationSurfaceFrame frame,
        NavigationPlan plan,
        NavigationTopologyMatch? target,
        IReadOnlyDictionary<string, TScreen> screens);
}
