namespace AdamE.AppNav.Presentation;

/// <summary>
/// Says what the user did on the navigation surface that a reconciliation reports.
/// </summary>
/// <remarks>
/// <para>
/// The source is for what is recorded of a reconciliation, such as diagnostics. It does not change what a
/// reconciliation leads to: the state that is reconciled is the target state it reports, whatever its source.
/// </para>
/// <para>
/// The numbers of these values are not a storage format: nothing in the library stores a source by its number, and
/// code that stores one should store its name. The numbers are still fixed once released, because a value is
/// compiled into the code that uses it: a new source takes a number that none has had, and none is renumbered.
/// </para>
/// </remarks>
public enum NavigationReconciliationSource
{
    /// <summary>
    /// The presenter does not say what the user did, or it is none of the other values. It is the default value.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The user went back by a gesture or a control of the host, such as a swipe back or a system Back button, and
    /// the surface already shows where that led.
    /// </summary>
    HostBack = 1,

    /// <summary>
    /// The user dismissed a modal, as by swiping a sheet down.
    /// </summary>
    ModalDismissed = 2,

    /// <summary>
    /// The user chose another branch of a branch host, as by tapping a tab.
    /// </summary>
    BranchChanged = 3,
}
