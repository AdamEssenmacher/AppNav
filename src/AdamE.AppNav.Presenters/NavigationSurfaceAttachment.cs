namespace AdamE.AppNav.Presenters;

/// <summary>
/// Identifies one attachment of a host. A replacement makes its predecessor's callbacks inert.
/// </summary>
internal sealed class NavigationSurfaceAttachment : IAsyncDisposable
{
    private volatile NavigationSurfacePresenter? _presenter;

    internal NavigationSurfaceAttachment(NavigationSurfacePresenter presenter)
    {
        _presenter = presenter;
    }

    /// <summary>
    /// Reports a completed user change from the given render. The presenter reads the entire surface.
    /// Never call for programmatic changes or transition previews. A report during rendering interrupts the write.
    /// Completion means the report was processed by the presenter. The router handles reconciliation separately.
    /// </summary>
    public ValueTask ReportChangeAsync(NavigationSurfaceFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return _presenter?.ReportChangeAsync(this, frame) ?? ValueTask.CompletedTask;
    }

    /// <summary>
    /// Drains any active transaction and detaches only this generation. The host disposes its surface afterwards.
    /// </summary>
    public ValueTask DisposeAsync() => _presenter?.DetachAsync(this) ?? ValueTask.CompletedTask;

    // A callback retained by an obsolete view must not keep the replacement host alive.
    internal void Invalidate() => _presenter = null;
}
