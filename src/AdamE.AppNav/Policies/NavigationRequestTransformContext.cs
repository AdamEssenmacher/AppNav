using AdamE.AppNav.Requests;
using AdamE.AppNav.State;

namespace AdamE.AppNav.Policies;

/// <summary>
/// What a request transformer is given: the request as it now is, the state the app is in, and the id of the
/// operation.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Request"/> is the request as the transformers before this one left it, which for the first is the
/// request the navigation was asked with, or the one a redirect put in its place. It has not been matched: for a
/// request made for a URI there is no route yet, and its metadata has only what it carried, without what a match
/// reads from the link.
/// </para>
/// <para>
/// A context is a class, not a record, so there is no <see langword="with"/> expression to copy it. It is immutable,
/// and safe to share across threads as far as its parts are. It is compared by reference: two contexts made from the
/// same parts are different contexts. Its <see cref="object.ToString"/> prints only the full name of its type, the
/// exceptions its constructor raises contain no part of it, the operation id included, and the constructor calls no
/// code of the app: it neither compares, hashes nor prints the request, the state or anything they hold.
/// </para>
/// </remarks>
public sealed class NavigationRequestTransformContext
{
    /// <summary>
    /// Initializes a context, as the code that runs a navigation does for each transformer it calls, and as a test
    /// does to call a transformer.
    /// </summary>
    /// <param name="request">The request as it now is.</param>
    /// <param name="currentState">
    /// The state the app is in. It can be <see cref="NavigationState.Empty"/>, which has no window.
    /// </param>
    /// <param name="operationId">
    /// The id of the operation, which ties together what is recorded of it. Not empty and not only white space, and
    /// of any length. It is kept exactly as given, with any leading or trailing white space.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="request"/>, <paramref name="currentState"/> or <paramref name="operationId"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="operationId"/> is empty or only white space. The arguments are checked in order: the request,
    /// the current state, the operation id. The exception's <see cref="ArgumentException.ParamName"/> names the
    /// first that is wrong.
    /// </exception>
    public NavigationRequestTransformContext(
        RouterNavigationRequest request,
        NavigationState currentState,
        string operationId)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(currentState);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);

        Request = request;
        CurrentState = currentState;
        OperationId = operationId;
    }

    /// <summary>
    /// Gets the request as it now is, which a transformer keeps or returns another in place of.
    /// </summary>
    public RouterNavigationRequest Request { get; }

    /// <summary>
    /// Gets the state the app is in. It can be <see cref="NavigationState.Empty"/>, whose
    /// <see cref="NavigationState.ActiveWindow"/> is <see langword="null"/>.
    /// </summary>
    public NavigationState CurrentState { get; }

    /// <summary>
    /// Gets the id of the operation, exactly as it was given. It is for what is recorded of the operation, such as
    /// diagnostics, and is no part of where the navigation goes. It is the same for every transformer of one
    /// navigation, however often a redirect runs them.
    /// </summary>
    public string OperationId { get; }
}
