namespace AdamE.AppNav.Back;

/// <summary>How the router handled one Back.</summary>
public enum BackNavigationStatus
{
    /// <summary>The presenter showed the plan and the router committed it.</summary>
    Completed = 1,

    /// <summary>A policy vetoed the plan or the requesting modal was stale. The host must consume the Back.</summary>
    Canceled = 2,

    /// <summary>No plan was available. The host may apply its own root behavior.</summary>
    Unhandled = 3,
}
