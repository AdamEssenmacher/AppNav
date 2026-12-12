namespace AdamE.AppNav.Back;

/// <summary>The outcome of a Back that finished without throwing.</summary>
public sealed class BackNavigationResult
{
    internal BackNavigationResult(string operationId, BackNavigationStatus status, NavigationResult? result = null)
    {
        OperationId = operationId;
        Status = status;
        NavigationResult = result;
    }

    /// <summary>Gets the id shared with diagnostics, even when nothing was committed.</summary>
    public string OperationId { get; }

    /// <summary>Gets whether the router committed, consumed or yielded this Back.</summary>
    public BackNavigationStatus Status { get; }

    /// <summary>Gets the commit for a completed Back, otherwise <see langword="null"/>.</summary>
    public NavigationResult? NavigationResult { get; }
}
