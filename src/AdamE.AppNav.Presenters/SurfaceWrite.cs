namespace AdamE.AppNav.Presenters;

// A user gesture during an asynchronous write cannot queue behind that write. The host might
// be waiting for the gesture callback to return before it can finish the transition.
internal sealed class SurfaceWrite(
    NavigationSurfaceAttachment attachment,
    NavigationSurfaceFrame? previous,
    NavigationSurfaceFrame next)
{
    private const int Rendering = 0;
    private const int Interrupted = 1;
    private const int Settling = 2;
    private int _state = Rendering;

    public bool TryInterrupt(NavigationSurfaceAttachment source, NavigationSurfaceFrame frame)
    {
        if (source != attachment || (frame != next && frame != previous))
            return false;

        return Interlocked.CompareExchange(ref _state, Interrupted, Rendering) != Settling;
    }

    public async ValueTask ExecuteAsync(
        INavigationSurface surface,
        INavigationSurfaceTransaction transaction,
        NavigationSurfaceSnapshot? before,
        Func<NavigationSurfaceSnapshot?, bool> matches,
        Action invalidate,
        CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            await transaction.ApplyAsync(token);
            if (!matches(surface.Read()))
                throw new InvalidOperationException("The surface did not show the requested frame.");

            token.ThrowIfCancellationRequested();
            if (Interlocked.Exchange(ref _state, Settling) == Interrupted)
                throw new InvalidOperationException("The user changed the surface during presentation.");

            transaction.Commit();
        }
        catch (Exception failure)
        {
            try
            {
                await transaction.RollbackAsync();
                var restored = surface.Read();
                if (before is null ? restored is not null : !before.Matches(restored))
                    throw new InvalidOperationException("Rollback did not restore the original frame.");
            }
            catch (Exception rollback)
            {
                invalidate();
                throw new AggregateException(failure, rollback);
            }

            throw;
        }
    }
}
