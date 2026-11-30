using AdamE.AppNav.Requests;
using Xunit;

namespace AdamE.AppNav.Tests.Requests;

public sealed class NavigationRequestProvenanceTests
{
    // A value that no message or text of a provenance must repeat.
    private const string Secret = "s3cret-value";

    // Texts that are empty or only white space: a space, a tab, and a mix of a space, a tab, a line feed, a carriage
    // return, a no-break space and an em space.
    public static TheoryData<string> BlankTexts => new()
    {
        "",
        " ",
        "\t",
        " \t\n\r\u00A0\u2003",
    };

    [Fact]
    public void AProvenanceWithNothingKnownHasNoParts()
    {
        NavigationRequestProvenance provenance = new();

        Assert.Null(provenance.Provider);
        Assert.Null(provenance.OriginalUri);
        Assert.Null(provenance.ReferrerUri);
        Assert.Null(provenance.CorrelationId);
        Assert.Null(provenance.IsColdStart);
        Assert.Empty(provenance.Attributes);
    }

    [Fact]
    public void AProvenanceKeepsEveryPartGiven()
    {
        Uri original = new("https://example.com/items/42?utm=spring");
        Uri referrer = new("https://search.example/results");

        NavigationRequestProvenance provenance = new(
            provider: "branch",
            originalUri: original,
            referrerUri: referrer,
            correlationId: "click-7",
            isColdStart: true,
            attributes: new Dictionary<string, string> { ["channel"] = "email", ["feature"] = "share" });

        Assert.Equal("branch", provenance.Provider);
        Assert.Same(original, provenance.OriginalUri);
        Assert.Same(referrer, provenance.ReferrerUri);
        Assert.Equal("click-7", provenance.CorrelationId);
        Assert.True(provenance.IsColdStart);
        Assert.Equal(2, provenance.Attributes.Count);
        Assert.Equal("email", provenance.Attributes["channel"]);
        Assert.Equal("share", provenance.Attributes["feature"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhetherTheRequestArrivedAtAColdStartIsKeptAsGiven(bool isColdStart)
    {
        Assert.Equal(isColdStart, new NavigationRequestProvenance(isColdStart: isColdStart).IsColdStart);
    }

    // The texts are kept exactly as given: nothing is trimmed and case is kept.
    [Theory]
    [InlineData(" Branch ")]
    [InlineData("firebase-push")]
    public void TheProviderAndTheCorrelationIdAreKeptAsGiven(string text)
    {
        NavigationRequestProvenance provenance = new(provider: text, correlationId: text);

        Assert.Equal(text, provenance.Provider);
        Assert.Equal(text, provenance.CorrelationId);
    }

    [Theory]
    [MemberData(nameof(BlankTexts))]
    public void ABlankProviderThrows(string provider)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestProvenance(provider: provider));

        Assert.Equal("provider", exception.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankTexts))]
    public void ABlankCorrelationIdThrows(string correlationId)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestProvenance(correlationId: correlationId));

        Assert.Equal("correlationId", exception.ParamName);
    }

    [Fact]
    public void TheProviderIsCheckedBeforeTheCorrelationId()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestProvenance(provider: " ", correlationId: " "));

        Assert.Equal("provider", exception.ParamName);
    }

    // A relative URI is kept too: a provider can hand over a path with no scheme.
    [Fact]
    public void TheUrisCanBeRelative()
    {
        Uri relative = new("/items/42", UriKind.Relative);

        NavigationRequestProvenance provenance = new(originalUri: relative, referrerUri: relative);

        Assert.Same(relative, provenance.OriginalUri);
        Assert.Same(relative, provenance.ReferrerUri);
    }

    [Fact]
    public void NullOrEmptyAttributesGiveNone()
    {
        Assert.Empty(new NavigationRequestProvenance(attributes: null).Attributes);
        Assert.Empty(new NavigationRequestProvenance(attributes: []).Attributes);
        Assert.Empty(new NavigationRequestProvenance(attributes: new Dictionary<string, string>()).Attributes);
    }

    // Names are any text, the empty string included, and are looked up ordinally and case-sensitively. A value can be
    // empty.
    [Fact]
    public void AttributeNamesAreCaseSensitiveAndValuesCanBeEmpty()
    {
        NavigationRequestProvenance provenance = new(attributes:
        [
            new("channel", "email"),
            new("Channel", "push"),
            new("", "unnamed"),
            new("empty", ""),
        ]);

        Assert.Equal(4, provenance.Attributes.Count);
        Assert.Equal("email", provenance.Attributes["channel"]);
        Assert.Equal("push", provenance.Attributes["Channel"]);
        Assert.Equal("unnamed", provenance.Attributes[""]);
        Assert.Equal("", provenance.Attributes["empty"]);
        Assert.False(provenance.Attributes.ContainsKey("CHANNEL"));
        Assert.False(provenance.Attributes.TryGetValue("missing", out _));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void AnAttributeWithANullNameOrValueThrowsAndIsNamedByItsPosition(int position, bool nullName)
    {
        KeyValuePair<string, string>[] attributes = [new("a", Secret), new("b", Secret)];
        attributes[position] = nullName ? new(null!, Secret) : new(Secret, null!);

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestProvenance(attributes: attributes));

        Assert.Equal("attributes", exception.ParamName);
        Assert.Contains($"position {position} ", exception.Message, StringComparison.Ordinal);
        Assert.Contains(nullName ? "null name" : "null value", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameAttributeNameTwiceThrows()
    {
        KeyValuePair<string, string>[] attributes = [new(Secret, "a"), new("other", "b"), new(Secret, "c")];

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new NavigationRequestProvenance(attributes: attributes));

        Assert.Equal("attributes", exception.ParamName);
        Assert.Contains("position 2 ", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheAttributesAreCopiedSoALaterChangeToTheirSourceDoesNotChangeTheProvenance()
    {
        Dictionary<string, string> source = new() { ["channel"] = "email" };

        NavigationRequestProvenance provenance = new(attributes: source);
        source["channel"] = "push";
        source["added"] = "later";

        Assert.Equal("email", Assert.Single(provenance.Attributes).Value);
    }

    [Fact]
    public void TheAttributesAreEnumeratedOnce()
    {
        var enumerations = 0;
        IEnumerable<KeyValuePair<string, string>> Attributes()
        {
            enumerations++;
            yield return new("a", "1");
            yield return new("b", "2");
        }

        NavigationRequestProvenance provenance = new(attributes: Attributes());

        Assert.Equal(1, enumerations);
        Assert.Equal(2, provenance.Attributes.Count);
    }

    [Fact]
    public void TheAttributesCannotBeChanged()
    {
        NavigationRequestProvenance provenance = new(attributes: new Dictionary<string, string> { ["a"] = "1" });

        Assert.IsNotType<Dictionary<string, string>>(provenance.Attributes);
        IDictionary<string, string> dictionary =
            Assert.IsAssignableFrom<IDictionary<string, string>>(provenance.Attributes);
        Assert.True(dictionary.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => dictionary["a"] = "2");
        Assert.Throws<NotSupportedException>(() => dictionary.Add("b", "2"));
        Assert.Same(provenance.Attributes, provenance.Attributes);
    }

    [Fact]
    public void ProvenancesWithEveryPartEqualAreEqual()
    {
        NavigationRequestProvenance left = Full();
        NavigationRequestProvenance right = Full();

        Assert.NotSame(left, right);
        Assert.True(left.Equals(right));
        Assert.True(left.Equals((object)right));
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.Equal(new NavigationRequestProvenance(), new NavigationRequestProvenance());
        Assert.Equal(new NavigationRequestProvenance().GetHashCode(), new NavigationRequestProvenance().GetHashCode());
    }

    // The order the attributes were given in does not count.
    [Fact]
    public void TheOrderOfTheAttributesDoesNotCount()
    {
        NavigationRequestProvenance left = new(attributes: [new("a", "1"), new("b", "2"), new("c", "3")]);
        NavigationRequestProvenance right = new(attributes: [new("c", "3"), new("a", "1"), new("b", "2")]);

        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    public static TheoryData<string, NavigationRequestProvenance> DifferentProvenances => new()
    {
        { "another provider", Full(provider: "other") },
        { "a provider that differs in case", Full(provider: "Branch") },
        { "no provider", Full(provider: null) },
        { "another original URI", Full(originalUri: new Uri("https://example.com/items/43")) },
        { "no original URI", Full(originalUri: null) },
        { "another referrer URI", Full(referrerUri: new Uri("https://other.example/")) },
        { "no referrer URI", Full(referrerUri: null) },
        { "another correlation id", Full(correlationId: "click-8") },
        { "no correlation id", Full(correlationId: null) },
        { "not a cold start", Full(isColdStart: false) },
        { "an unknown cold start", Full(isColdStart: null) },
        { "another attribute value", Full(attributes: [new("channel", "push"), new("feature", "share")]) },
        { "another attribute name", Full(attributes: [new("Channel", "email"), new("feature", "share")]) },
        { "an attribute fewer", Full(attributes: [new("channel", "email")]) },
        {
            "an attribute more",
            Full(attributes: [new("channel", "email"), new("feature", "share"), new("extra", "1")])
        },
        { "the attribute values exchanged", Full(attributes: [new("channel", "share"), new("feature", "email")]) },
        { "no attributes", Full(attributes: []) },
        { "nothing known", new NavigationRequestProvenance() },
    };

    [Theory]
    [MemberData(nameof(DifferentProvenances))]
    public void ProvenancesThatDifferAreNotEqual(string difference, NavigationRequestProvenance other)
    {
        NavigationRequestProvenance provenance = Full();

        Assert.False(provenance.Equals(other), difference);
        Assert.False(other.Equals(provenance), difference);
        Assert.False(provenance == other, difference);
        Assert.True(provenance != other, difference);
    }

    // A provenance records a link as it arrived, so its URIs are compared by their text. System.Uri would call each
    // of these pairs equal: it ignores the fragment and the user information of an absolute URI, and the case of its
    // scheme and host. Any of them can be what tells one link from another.
    [Theory]
    [InlineData("https://example.com/p#a", "https://example.com/p#b")]
    [InlineData("https://example.com/p#token=one", "https://example.com/p")]
    [InlineData("https://alice@example.com/p", "https://bob@example.com/p")]
    [InlineData("https://example.com/p", "https://EXAMPLE.com/p")]
    [InlineData("https://example.com/p", "HTTPS://example.com/p")]
    [InlineData("https://example.com", "https://example.com/")]
    public void UrisThatDifferInTextAreDifferentAlthoughSystemUriCallsThemEqual(string first, string second)
    {
        Assert.Equal(new Uri(first), new Uri(second));

        foreach (bool referrer in new[] { false, true })
        {
            NavigationRequestProvenance left = referrer
                ? new NavigationRequestProvenance(referrerUri: new Uri(first))
                : new NavigationRequestProvenance(originalUri: new Uri(first));
            NavigationRequestProvenance right = referrer
                ? new NavigationRequestProvenance(referrerUri: new Uri(second))
                : new NavigationRequestProvenance(originalUri: new Uri(second));

            Assert.False(left.Equals(right));
            Assert.False(right.Equals(left));
            Assert.True(left != right);
        }
    }

    // Two URIs made from the same text are equal, whether or not they are the same instance, relative ones included.
    [Theory]
    [InlineData("https://example.com/p?x=1#a", UriKind.Absolute)]
    [InlineData("/p?x=1#a", UriKind.Relative)]
    public void UrisMadeFromTheSameTextAreEqual(string text, UriKind kind)
    {
        NavigationRequestProvenance left = new(originalUri: new Uri(text, kind), referrerUri: new Uri(text, kind));
        NavigationRequestProvenance right = new(originalUri: new Uri(text, kind), referrerUri: new Uri(text, kind));

        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    // The same text can make an absolute URI and a relative one: on Unix-like platforms '/p' with no kind is an
    // implicit file URI. They are different links, so a provenance holding one does not equal one holding the other.
    [Fact]
    public void AnAbsoluteAndARelativeUriMadeFromTheSameTextAreDifferent()
    {
        const string Text = "/p";
        if (!Uri.TryCreate(Text, UriKind.Absolute, out Uri? absolute))
            Assert.Skip("On this platform a string that starts with '/' is not an absolute URI.");

        Uri relative = new(Text, UriKind.Relative);
        Assert.Equal(absolute.OriginalString, relative.OriginalString);
        Assert.True(absolute.IsAbsoluteUri);

        foreach (bool referrer in new[] { false, true })
        {
            NavigationRequestProvenance left = referrer
                ? new NavigationRequestProvenance(referrerUri: absolute)
                : new NavigationRequestProvenance(originalUri: absolute);
            NavigationRequestProvenance right = referrer
                ? new NavigationRequestProvenance(referrerUri: relative)
                : new NavigationRequestProvenance(originalUri: relative);

            Assert.False(left.Equals(right));
            Assert.False(right.Equals(left));
            Assert.True(left != right);
        }
    }

    // The hash code follows the text too, so links that differ only in a fragment do not all land in one bucket.
    [Fact]
    public void TheHashCodeDependsOnTheFragmentOfAUri()
    {
        var codes = new HashSet<int>();
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            codes.Add(new NavigationRequestProvenance(originalUri: new Uri("https://example.com/p#" + text))
                .GetHashCode());
        }

        Assert.True(codes.Count > 1);
    }

    // An exception from the collection of attributes is not the constructor's: it leaves unchanged, with its own
    // message, so the promise that a message contains no name or value covers only what the constructor raises.
    [Fact]
    public void AnExceptionFromTheAttributesWhileEnumeratedPropagatesUnchanged()
    {
        var thrown = new FormatException("quotes " + Secret);
        IEnumerable<KeyValuePair<string, string>> Attributes()
        {
            yield return new("a", "1");
            throw thrown;
        }

        FormatException exception = Assert.Throws<FormatException>(
            () => new NavigationRequestProvenance(attributes: Attributes()));

        Assert.Same(thrown, exception);
    }

    // Unequal provenances may share a hash code, so this counts the distinct codes of ten that differ in one part
    // rather than requiring any two to differ.
    [Fact]
    public void TheHashCodeDependsOnEveryPart()
    {
        var byProvider = new HashSet<int>();
        var byOriginalUri = new HashSet<int>();
        var byReferrerUri = new HashSet<int>();
        var byCorrelationId = new HashSet<int>();
        var byAttributeName = new HashSet<int>();
        var byAttributeValue = new HashSet<int>();
        for (var i = 0; i < 10; i++)
        {
            string text = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byProvider.Add(Full(provider: "p" + text).GetHashCode());
            byOriginalUri.Add(Full(originalUri: new Uri("https://example.com/" + text)).GetHashCode());
            byReferrerUri.Add(Full(referrerUri: new Uri("https://example.com/" + text)).GetHashCode());
            byCorrelationId.Add(Full(correlationId: "c" + text).GetHashCode());
            byAttributeName.Add(Full(attributes: [new("n" + text, "v")]).GetHashCode());
            byAttributeValue.Add(Full(attributes: [new("n", "v" + text)]).GetHashCode());
        }

        Assert.True(byProvider.Count > 1);
        Assert.True(byOriginalUri.Count > 1);
        Assert.True(byReferrerUri.Count > 1);
        Assert.True(byCorrelationId.Count > 1);
        Assert.True(byAttributeName.Count > 1);
        Assert.True(byAttributeValue.Count > 1);

        HashSet<int> byColdStart =
        [
            Full(isColdStart: true).GetHashCode(),
            Full(isColdStart: false).GetHashCode(),
            Full(isColdStart: null).GetHashCode(),
        ];
        Assert.True(byColdStart.Count > 1);
    }

    [Fact]
    public void AProvenanceEqualsItselfAndNotNullOrAnotherType()
    {
        NavigationRequestProvenance provenance = Full();
        NavigationRequestProvenance same = provenance;
        NavigationRequestProvenance? none = null;

        Assert.True(provenance.Equals(same));
        Assert.True(provenance == same);
        Assert.False(provenance.Equals((NavigationRequestProvenance?)null));
        Assert.False(provenance.Equals((object?)null));
        Assert.False(provenance.Equals("branch"));
        Assert.True(none == null);
        Assert.False(provenance == none);
        Assert.False(none == provenance);
        Assert.True(provenance != none);
    }

    // The URIs, the correlation id and the attributes can carry values private to the user.
    [Fact]
    public void ToStringShowsNothingOfWhatTheProvenanceHolds()
    {
        NavigationRequestProvenance provenance = new(
            provider: Secret,
            originalUri: new Uri("https://example.com/?token=" + Secret),
            referrerUri: new Uri("https://example.com/" + Secret),
            correlationId: Secret,
            isColdStart: true,
            attributes: [new(Secret, Secret)]);

        Assert.Equal("AdamE.AppNav.Requests.NavigationRequestProvenance", provenance.ToString());
    }

    // A provenance with every part given. Each parameter replaces one part; a part that can be null is replaced by
    // null only when the argument is given as null, which the Optional wrapper tells from an argument left out.
    private static NavigationRequestProvenance Full(
        Optional<string?> provider = default,
        Optional<Uri?> originalUri = default,
        Optional<Uri?> referrerUri = default,
        Optional<string?> correlationId = default,
        Optional<bool?> isColdStart = default,
        KeyValuePair<string, string>[]? attributes = null)
    {
        return new NavigationRequestProvenance(
            provider.Or("branch"),
            originalUri.Or(new Uri("https://example.com/items/42")),
            referrerUri.Or(new Uri("https://search.example/results")),
            correlationId.Or("click-7"),
            isColdStart.Or(true),
            attributes ?? [new("channel", "email"), new("feature", "share")]);
    }

    // An argument that may have been left out: a given value, null included, replaces the default.
    private readonly struct Optional<T>
    {
        private readonly T _value;
        private readonly bool _given;

        private Optional(T value)
        {
            _value = value;
            _given = true;
        }

        public static implicit operator Optional<T>(T value)
        {
            return new Optional<T>(value);
        }

        public T Or(T fallback)
        {
            return _given ? _value : fallback;
        }
    }
}
