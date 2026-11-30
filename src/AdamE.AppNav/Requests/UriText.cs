namespace AdamE.AppNav.Requests;

// How the requests layer compares URIs: by the text each was made from and by whether it is absolute. Uri's own
// equality ignores the fragment and the user information of an absolute URI, and the case of its scheme and host,
// any of which can be what tells one link from another, such as a token in a fragment. A request and its provenance
// record a link as it arrived, and both compare through here, so that they always compare alike.
internal static class UriText
{
    // Whether two URIs were made from the same text and are of the same kind; two that are both null are the same.
    public static bool Same(Uri? x, Uri? y)
    {
        if (x is null || y is null)
            return x is null && y is null;

        return x.IsAbsoluteUri == y.IsAbsoluteUri
            && string.Equals(x.OriginalString, y.OriginalString, StringComparison.Ordinal);
    }

    // Adds a URI to a hash code in a way that agrees with Same.
    public static void AddTo(ref HashCode hash, Uri? uri)
    {
        hash.Add(uri?.OriginalString, StringComparer.Ordinal);
    }
}
