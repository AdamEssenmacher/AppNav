namespace AdamE.AppNav.Presenters;

/// <summary>
/// One staged write. Calls run on the UI dispatcher. Only a verified commit or verified rollback
/// allows the transaction to release mounts. A failed restoration leaves both sets for host teardown.
/// </summary>
internal interface INavigationSurfaceTransaction
{
    /// <summary>
    /// Renders the staged frame and waits for its acknowledgement. When this returns or throws, no outstanding
    /// work may overwrite a subsequent rollback. Ignore late acknowledgements for any other frame.
    /// </summary>
    ValueTask ApplyAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Restores the previous frame and all its mounts, even after partial rendering. Keep staged resources
    /// until the presenter verifies the result and calls <see cref="CompleteRollback"/>.
    /// Runs without cancellation and can be called even if cancellation prevented the render from starting.
    /// </summary>
    ValueTask RollbackAsync();

    /// <summary>
    /// Releases staged resources synchronously after the presenter has verified restoration. This must
    /// not throw or change what is shown. A failed or unverifiable restoration skips this call.
    /// </summary>
    void CompleteRollback();

    /// <summary>
    /// Accepts the verified frame and releases superseded mounts synchronously without changing the visible
    /// navigation state. This must not throw. Perform fallible work before completing the render.
    /// </summary>
    void Commit();
}
