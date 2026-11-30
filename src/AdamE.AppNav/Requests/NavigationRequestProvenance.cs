using System.Collections.Frozen;

namespace AdamE.AppNav.Requests;

/// <summary>
/// What is known of how a navigation request reached the app: the provider that delivered it, the URI it arrived
/// as, and whatever else that provider can say, such as a correlation id.
/// </summary>
/// <remarks>
/// <para>
/// Provenance is context for the code that decides what to do with a request, and for diagnostics. It is not part
/// of where the request goes and is not read to find its route: a request with no provenance, or with another one,
/// leads to the same destination. The code that receives a request from outside the app, such as a link, a
/// notification or an SDK, is the one that knows these things, and gives as many of them as it knows. Every part is
/// optional, and nothing is guessed for a part that is not given.
/// </para>
/// <para>
/// The URIs, the correlation id and the attributes can carry values that are private to the user, such as a token
/// in a link. So a provenance's <see cref="object.ToString"/> prints none of them, and the
/// <see cref="ArgumentException"/>s its constructor raises do not contain them. An exception that the collection of
/// attributes throws while it is enumerated is not the constructor's: it propagates unchanged, with whatever its
/// message says. Do not put a secret in an attribute.
/// </para>
/// <para>
/// A provenance is immutable: the attributes are copied when it is made, so a later change to the collection they
/// came from does not change it, and it is safe to share across threads. Two provenances are equal when every part
/// is equal: the provider, the correlation id and the names and values of the attributes compared ordinally and
/// case-sensitively, whatever the order of the attributes, and each URI by the text it was made from, its
/// <see cref="Uri.OriginalString"/>, compared ordinally and case-sensitively, and by whether it is absolute. So two
/// links that differ only in a fragment, in user information or in the case of the host are different, although
/// <see cref="Uri"/> itself would call them equal, because a provenance records the link as it arrived;
/// <c>==</c> and <c>!=</c> agree with <see cref="Equals(NavigationRequestProvenance)"/>.
/// </para>
/// </remarks>
public sealed class NavigationRequestProvenance : IEquatable<NavigationRequestProvenance>
{
    private static readonly FrozenDictionary<string, string> NoAttributes =
        FrozenDictionary<string, string>.Empty;

    private readonly FrozenDictionary<string, string> _attributes;

    /// <summary>
    /// Initializes a provenance from the parts that are known.
    /// </summary>
    /// <param name="provider">
    /// The name of what delivered the request, such as <c>branch</c>, <c>firebase-push</c> or <c>qr-scanner</c>: a
    /// stable name the app chooses, not text shown to the user. <see langword="null"/> when it is not known;
    /// otherwise not empty and not only white space.
    /// </param>
    /// <param name="originalUri">
    /// The URI the request arrived as, before anything rewrote it, or <see langword="null"/> when it had none or it
    /// is not known.
    /// </param>
    /// <param name="referrerUri">
    /// The URI of what referred the user to the app, when the provider gives one that can be relied on, or
    /// <see langword="null"/>.
    /// </param>
    /// <param name="correlationId">
    /// An id that ties the request to the event that caused it, such as the id of a notification or of a click.
    /// <see langword="null"/> when there is none; otherwise not empty and not only white space.
    /// </param>
    /// <param name="isColdStart">
    /// Whether the request arrived as the app was starting, when the code that received it can tell, or
    /// <see langword="null"/> when it cannot.
    /// </param>
    /// <param name="attributes">
    /// Other things the provider says about the request, as names and values, or <see langword="null"/> for none.
    /// No name or value is <see langword="null"/>, and no name is given twice, compared ordinally and
    /// case-sensitively. They are enumerated once and copied.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="provider"/> or <paramref name="correlationId"/> is empty or only white space; or
    /// <paramref name="attributes"/> has a name or a value that is <see langword="null"/>, or the same name twice.
    /// The message does not contain a name or a value.
    /// </exception>
    /// <exception cref="Exception">
    /// Any exception that <paramref name="attributes"/> throws while it is enumerated, unchanged.
    /// </exception>
    public NavigationRequestProvenance(
        string? provider = null,
        Uri? originalUri = null,
        Uri? referrerUri = null,
        string? correlationId = null,
        bool? isColdStart = null,
        IEnumerable<KeyValuePair<string, string>>? attributes = null)
    {
        ThrowIfBlank(provider, nameof(provider));
        ThrowIfBlank(correlationId, nameof(correlationId));

        Provider = provider;
        OriginalUri = originalUri;
        ReferrerUri = referrerUri;
        CorrelationId = correlationId;
        IsColdStart = isColdStart;
        _attributes = attributes is null ? NoAttributes : Copy(attributes);
    }

    /// <summary>
    /// Gets the name of what delivered the request, or <see langword="null"/> when it is not known.
    /// </summary>
    public string? Provider { get; }

    /// <summary>
    /// Gets the URI the request arrived as, or <see langword="null"/> when it had none or it is not known.
    /// </summary>
    public Uri? OriginalUri { get; }

    /// <summary>
    /// Gets the URI of what referred the user to the app, or <see langword="null"/> when none is known.
    /// </summary>
    public Uri? ReferrerUri { get; }

    /// <summary>
    /// Gets the id that ties the request to the event that caused it, or <see langword="null"/> when there is none.
    /// </summary>
    public string? CorrelationId { get; }

    /// <summary>
    /// Gets whether the request arrived as the app was starting, or <see langword="null"/> when that is not known.
    /// </summary>
    public bool? IsColdStart { get; }

    /// <summary>
    /// Gets the other things the provider says about the request, by name. It is empty when there are none, and
    /// cannot be changed. Names are looked up ordinally and case-sensitively.
    /// </summary>
    public IReadOnlyDictionary<string, string> Attributes => _attributes;

    /// <summary>
    /// Determines whether this provenance equals another: whether every part is equal, the attributes whatever
    /// their order.
    /// </summary>
    /// <param name="other">The provenance to compare with.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public bool Equals(NavigationRequestProvenance? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        if (!string.Equals(Provider, other.Provider, StringComparison.Ordinal)
            || !string.Equals(CorrelationId, other.CorrelationId, StringComparison.Ordinal)
            || IsColdStart != other.IsColdStart
            || !SameText(OriginalUri, other.OriginalUri)
            || !SameText(ReferrerUri, other.ReferrerUri)
            || _attributes.Count != other._attributes.Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, string> attribute in _attributes)
        {
            if (!other._attributes.TryGetValue(attribute.Key, out string? value)
                || !string.Equals(attribute.Value, value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Determines whether this provenance equals an object: whether it is a provenance with every part equal.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>
    /// <see langword="true"/> when the object is an equal provenance; otherwise <see langword="false"/>.
    /// </returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as NavigationRequestProvenance);
    }

    /// <summary>
    /// Returns a hash code that agrees with <see cref="Equals(NavigationRequestProvenance)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        // The attributes are combined without regard to order, since equal provenances can hold them in any.
        var attributes = 0;
        foreach (KeyValuePair<string, string> attribute in _attributes)
        {
            attributes ^= HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(attribute.Key),
                StringComparer.Ordinal.GetHashCode(attribute.Value));
        }

        var hash = new HashCode();
        hash.Add(Provider, StringComparer.Ordinal);
        hash.Add(OriginalUri?.OriginalString, StringComparer.Ordinal);
        hash.Add(ReferrerUri?.OriginalString, StringComparer.Ordinal);
        hash.Add(CorrelationId, StringComparer.Ordinal);
        hash.Add(IsColdStart);
        hash.Add(_attributes.Count);
        hash.Add(attributes);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Determines whether two provenances are equal, as <see cref="Equals(NavigationRequestProvenance)"/> does; two
    /// that are both <see langword="null"/> are equal.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are equal; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(NavigationRequestProvenance? left, NavigationRequestProvenance? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Determines whether two provenances are not equal: the opposite of the equality operator.
    /// </summary>
    /// <param name="left">The first to compare.</param>
    /// <param name="right">The second to compare.</param>
    /// <returns><see langword="true"/> when they are not equal; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(NavigationRequestProvenance? left, NavigationRequestProvenance? right)
    {
        return !(left == right);
    }

    // Whether two URIs were made from the same text and are of the same kind. Uri's own equality ignores the fragment
    // and the user information of an absolute URI, and the case of its scheme and host, any of which can be what
    // tells one link from another, such as a token in a fragment.
    private static bool SameText(Uri? x, Uri? y)
    {
        if (x is null || y is null)
            return x is null && y is null;

        return x.IsAbsoluteUri == y.IsAbsoluteUri
            && string.Equals(x.OriginalString, y.OriginalString, StringComparison.Ordinal);
    }

    // The message does not contain the text, which for a correlation id can come from outside the app.
    private static void ThrowIfBlank(string? text, string paramName)
    {
        if (text is not null && string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException(
                "The text is empty or only white space. Pass null when it is not known.",
                paramName);
        }
    }

    // Enumerated one pair at a time into a dictionary of the provenance's own, so that the source never receives
    // anything of it that it could change. The messages give the position of a pair, not its name or value.
    private static FrozenDictionary<string, string> Copy(IEnumerable<KeyValuePair<string, string>> attributes)
    {
        var copy = new Dictionary<string, string>(StringComparer.Ordinal);
        var position = 0;
        foreach (KeyValuePair<string, string> attribute in attributes)
        {
            if (attribute.Key is null || attribute.Value is null)
            {
                throw new ArgumentException(
                    $"The attribute at position {position} has a null " +
                    $"{(attribute.Key is null ? "name" : "value")}. Leave out an attribute that has no value.",
                    nameof(attributes));
            }

            if (!copy.TryAdd(attribute.Key, attribute.Value))
            {
                throw new ArgumentException(
                    $"The attribute at position {position} has the name of an earlier attribute. The names of the " +
                    "attributes must be distinct, compared ordinally and case-sensitively.",
                    nameof(attributes));
            }

            position++;
        }

        return copy.Count == 0 ? NoAttributes : copy.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
