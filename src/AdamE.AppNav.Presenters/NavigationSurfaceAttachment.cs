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

    // Admission and invalidation occur in serialized presenter turns. Native event handlers
    // must consult that ownership even if attachment continuations finish out of order.
    internal bool IsActive => _presenter is not null;

    /// <summary>
    /// Reports a completed user change from the given render. The presenter reads the entire surface.
    /// Never call for programmatic changes or transition previews. During a write, callbacks complete immediately.
    /// Only the previous or pending frame can interrupt the write before commit or rollback starts. After
    /// the write, completion means the presenter processed the report. The router handles reconciliation separately.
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
