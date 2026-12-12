namespace AdamE.AppNav.Presenters;

/// <summary>
/// Identifies one render by reference, even when all route entry ids stay the same. Native callbacks retain
/// this token while the rendered frame is live. It holds no routes, leases or host objects.
/// </summary>
internal sealed class NavigationSurfaceFrame
{
    internal NavigationSurfaceFrame()
    {
    }
}
