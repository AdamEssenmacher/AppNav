namespace AdamE.AppNav.Presenters;

/// <summary>
/// One staged write. Calls run on the UI dispatcher. After preparation, either commit or rollback releases
/// the transaction's resources.
/// </summary>
internal interface INavigationSurfaceTransaction
{
    /// <summary>
    /// Renders the staged frame and waits for its acknowledgement. When this returns or throws, no outstanding
    /// work may overwrite a subsequent rollback. Ignore late acknowledgements for any other frame.
    /// </summary>
    ValueTask ApplyAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Restores the previous frame and all its mounts, even after partial rendering. Releases staged resources.
    /// Successful completion guarantees that no staged screen is still in use by the host. If restoration
    /// fails, throw and keep any mounts the host may still use until host teardown.
    /// Runs without cancellation and can be called even if cancellation prevented the render from starting.
    /// </summary>
    ValueTask RollbackAsync();

    /// <summary>
    /// Accepts the verified frame and releases superseded mounts synchronously without changing the visible
    /// navigation state. This must not throw. Perform fallible work before completing the render.
    /// </summary>
    void Commit();
}
