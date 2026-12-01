namespace AdamE.AppNav.Planning;

/// <summary>
/// Says which change to where the app is an <see cref="INavigationModel"/> is asked to make for a route.
/// </summary>
/// <remarks>
/// <para>
/// A request asks for a contextual change with its disposition:
/// <see cref="Requests.RouterNavigationDisposition.Contextual"/> asks for <see cref="Push"/>, and
/// <see cref="Requests.RouterNavigationDisposition.ReplaceCurrent"/> for <see cref="ReplaceTop"/>. A model is
/// given the change and not the disposition, since what
/// <see cref="Requests.RouterNavigationDisposition.Auto"/> means is decided by the planner that asks the model.
/// </para>
/// <para>
/// The numbers of these values are not a storage format: nothing in the library stores a change by its number, and
/// code that stores one should store its name. The numbers are still fixed once released, because a value is
/// compiled into the code that uses it: a new change takes a number that none has had, and none is renumbered.
/// </para>
/// </remarks>
public enum ContextualChange
{
    /// <summary>
    /// The route is added to where the app is, as pushing it onto the current stack does. It is the default value.
    /// </summary>
    Push = 0,

    /// <summary>
    /// The route is put in place of what is on top of where the app is.
    /// </summary>
    ReplaceTop = 1,
}
