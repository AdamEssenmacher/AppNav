using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;

namespace AdamE.AppNav.Presenters;

/// <summary>
/// A replaceable host for a stack and an optional modal. The presenter calls it on its UI dispatcher.
/// The host owns the surface and keeps it usable until detachment completes.
/// </summary>
internal interface INavigationSurface
{
    /// <summary>
    /// Reads the actual mounted frame on the UI thread, including changes made directly by the user.
    /// Returns null before the first render. A successful render of an empty state has a frame and no entries.
    /// </summary>
    NavigationSurfaceSnapshot? Read();

    /// <summary>
    /// Releases any mounts no longer used after a verified native change. Runs synchronously on the UI
    /// dispatcher. Must not throw or change what is visible. Keep outgoing mounts alive until animations finish.
    /// </summary>
    void AcceptReconciliation(NavigationTopologyMatch? target);

    /// <summary>
    /// Stages a change without altering what is visible. On failure, releases any resources it staged before
    /// throwing. The target is null for an empty state. A refresh rebuilds the entire presentation.
    /// </summary>
    /// <remarks>
    /// Capture the actual previous presentation for rollback. The context holds the router's current state,
    /// which can differ from that presentation. Its lease scope lasts only until the presenter returns.
    /// Keep input disabled through commit or rollback. Never wait for a router operation in a surface callback.
    /// </remarks>
    INavigationSurfaceTransaction Prepare(
        NavigationSurfaceFrame frame,
        NavigationPlan plan,
        NavigationPresentationContext context,
        NavigationTopologyMatch? target);
}
