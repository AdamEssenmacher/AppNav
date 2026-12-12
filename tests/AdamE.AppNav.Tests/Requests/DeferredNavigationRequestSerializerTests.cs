using AdamE.AppNav.Requests;
using AdamE.AppNav.Routing;
using AdamE.AppNav.Tests.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Requests;

public sealed class DeferredNavigationRequestSerializerTests
{
    private const string Snapshot = """
        {"version":1,"target":"/products/42","source":"Push","disposition":"Canonical",
         "windowId":"right","timestamp":"2025-06-13T01:02:03.1234567-04:00","provider":"provider",
         "metadata":{"int:step":"2"}}
        """;

    private static readonly RouteMetadataKey<int> Step = new("step");
    private static readonly RouteMetadataKey<string> Campaign = new("campaign");
    private static readonly RouteTable Table = new RouteTableBuilder()
        .Map("/products/{id}", c => new ProductRoute(c.Path("id")), f => f.Path("id", r => r.Id))
        .AddQueryMetadata(Step)
        .AddQueryMetadata(Campaign)
        .Build();
    private static readonly DeferredNavigationMetadata Selection = DeferredNavigationMetadata.Empty.WithPersistentKey(Step);
    private static readonly DeferredNavigationRequestSerializer Serializer = new(Table, Selection);

    [Fact]
    public void VersionOneRestoresEveryRetainedFieldAndReserializesStably()
    {
        var request = Serializer.Deserialize(Snapshot);

        Assert.Null(request.Route);
        Assert.False(request.Uri!.IsAbsoluteUri);
        Assert.Equal("/products/42", request.Uri.OriginalString);
        Assert.Equal(NavigationRequestSource.Push, request.Source);
        Assert.Equal(RouterNavigationDisposition.Canonical, request.Disposition);
        Assert.Equal("right", request.WindowId);
        Assert.True(request.Timestamp.EqualsExact(
            new DateTimeOffset(2025, 6, 13, 1, 2, 3, TimeSpan.FromHours(-4)).AddTicks(1234567)));
        Assert.Equal(new NavigationRequestProvenance("provider"), request.Provenance);
        Assert.Equal(RouteMetadata.Empty.With(Step, 2), request.Metadata);

        string snapshot = Serializer.Serialize(request);
        Assert.Equal(request, Serializer.Deserialize(snapshot));
        Assert.Equal(snapshot, Serializer.Serialize(request.WithTarget(new ProductRoute("42"))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Z")]
    [InlineData("-00:00")]
    public void TimestampRequiresAnExplicitCanonicalOffset(string suffix)
    {
        Assert.Throws<FormatException>(() => Serializer.Deserialize(Snapshot.Replace("-04:00", suffix)));
    }

    [Theory]
    [InlineData("+00:00", 0)]
    [InlineData("+05:45", 345)]
    [InlineData("-04:00", -240)]
    public void TimestampPreservesOffsetAndEveryTickAcrossStorage(string suffix, int minutes)
    {
        var request = Serializer.Deserialize(Snapshot.Replace("-04:00", suffix));
        var expected = new DateTimeOffset(2025, 6, 13, 1, 2, 3, TimeSpan.FromMinutes(minutes)).AddTicks(1234567);
        Assert.True(expected.EqualsExact(request.Timestamp));
        Assert.True(expected.EqualsExact(Serializer.Deserialize(Serializer.Serialize(request)).Timestamp));
    }

    [Fact]
    public void LinksKeepOnlyFormattedIdentityAndSelectedMetadataWithRequestEntriesWinning()
    {
        var uri = new Uri("https://private@private.example/products/42?step=1&campaign=private&token=private#private");
        var provenance = new NavigationRequestProvenance("provider", uri, uri, "private", true,
            new Dictionary<string, string> { ["private"] = "private" });
        var request = RouterNavigationRequest.FromUri(uri, NavigationRequestSource.AppLink,
            RouteMetadata.Empty.With(new RouteMetadataKey<int>("step"), 2)
                .With(new RouteMetadataKey<string>("step"), "private"), provenance: provenance);

        string snapshot = Serializer.Serialize(request);
        Assert.DoesNotContain("private", snapshot);
        var restored = Serializer.Deserialize(snapshot);
        Assert.Equal("/products/42", restored.Uri!.OriginalString);
        Assert.Equal(new NavigationRequestProvenance("provider"), restored.Provenance);
        Assert.Equal(RouteMetadata.Empty.With(Step, 2), restored.Metadata);
        Assert.Equal(RouteMetadata.Empty.With(Step, 1),
            Serializer.Deserialize(Serializer.Serialize(request.WithMetadata(RouteMetadata.Empty))).Metadata);
    }

    [Fact]
    public void QueryValuesThatIdentifyTheRouteSurviveWithoutAnyMetadata()
    {
        var routes = new RouteTableBuilder()
            .Map("/orders/{id}", c => new OrderRoute(c.Path("id"), c.TryGetQuery("tab", out string? tab) ? tab : null),
                f => f.Path("id", r => r.Id).Query("tab", r => r.Tab))
            .AddQueryMetadata(Campaign)
            .Build();
        var serializer = new DeferredNavigationRequestSerializer(routes);
        var request = RouterNavigationRequest.FromUri(
            new Uri("/orders/42?campaign=private&tab=paid", UriKind.Relative), NavigationRequestSource.AppLink);

        var restored = serializer.Deserialize(serializer.Serialize(request));
        Assert.Equal("/orders/42?tab=paid", restored.Uri!.OriginalString);
        Assert.Equal(RouteMetadata.Empty, restored.Metadata);
    }

    [Fact]
    public void InvalidUnicodeInSnapshotsDoesNotBecomeAReplacementCharacter()
    {
        Assert.Throws<FormatException>(() => Serializer.Deserialize(Snapshot.Replace("right", "\ud800")));
        Assert.Throws<FormatException>(() => Serializer.Deserialize(Snapshot.Replace("right", @"\ud800")));
    }

    [Fact]
    public void DefaultSelectionDropsAllKeysOnWriteAndRetiredKeysOnRead()
    {
        var serializer = new DeferredNavigationRequestSerializer(Table);
        var request = RouterNavigationRequest.FromRoute(new ProductRoute("42"), NavigationRequestSource.Test,
            RouteMetadata.Empty.With(Step, 2).With(Campaign, "private"),
            provenance: new NavigationRequestProvenance(correlationId: "private"));

        string snapshot = serializer.Serialize(request);
        Assert.DoesNotContain("private", snapshot);
        Assert.DoesNotContain("step", snapshot);
        Assert.Null(serializer.Deserialize(snapshot).Provenance);
        Assert.Equal(RouteMetadata.Empty, serializer.Deserialize(Snapshot).Metadata);
    }

    [Fact]
    public void KeysAreOrdinalTypedAndCanContainColons()
    {
        var text = new RouteMetadataKey<string>("step");
        var other = new RouteMetadataKey<string>("Step");
        var colon = new RouteMetadataKey<string>(":step");
        var serializer = new DeferredNavigationRequestSerializer(Table,
            Selection.WithPersistentKey(text).WithPersistentKey(colon).WithPersistentKey(Step));
        var keep = RouteMetadata.Empty.With(text, "").With(colon, "🍎").With(Step, 3);
        var request = Serializer.Deserialize(Snapshot).WithMetadata(keep.With(other, "private"));

        string snapshot = serializer.Serialize(request);
        Assert.DoesNotContain("private", snapshot);
        Assert.Equal(keep, serializer.Deserialize(snapshot).Metadata);
        Assert.Equal(RouteMetadata.Empty.With(Step, 3), Serializer.Deserialize(snapshot).Metadata);
    }

    [Fact]
    public void EachBuiltInScalarHasAnInvariantRoundTrip()
    {
        Check("text");
        Check(false);
        Check(Guid.NewGuid());
        Check(decimal.MaxValue);
        Check(float.Epsilon);
        Check(double.MinValue);
        Check(sbyte.MinValue);
        Check(byte.MaxValue);
        Check(short.MinValue);
        Check(ushort.MaxValue);
        Check(int.MinValue);
        Check(uint.MaxValue);
        Check(long.MinValue);
        Check(ulong.MaxValue);

        static void Check<T>(T value) where T : notnull
        {
            var key = new RouteMetadataKey<T>("key");
            var serializer = new DeferredNavigationRequestSerializer(Table,
                DeferredNavigationMetadata.Empty.WithPersistentKey(key));
            var metadata = RouteMetadata.Empty.With(key, value);
            var request = Serializer.Deserialize(Snapshot).WithMetadata(metadata);
            Assert.Equal(metadata, serializer.Deserialize(serializer.Serialize(request)).Metadata);
        }
    }

    [Theory]
    [InlineData("/missing")]
    [InlineData("/products/42?step=private")]
    public void UnmatchedOrInvalidLinksCannotBeStored(string text)
    {
        var request = RouterNavigationRequest.FromUri(new Uri(text, UriKind.Relative), NavigationRequestSource.AppLink);
        var error = Assert.Throws<InvalidOperationException>(() => Serializer.Serialize(request));
        Assert.DoesNotContain(text, error.ToString());
    }

    [Fact]
    public void UnmappedAndLossyRoutesCannotBeStored()
    {
        var request = Serializer.Deserialize(Snapshot);
        Assert.Throws<InvalidOperationException>(() => Serializer.Serialize(request.WithTarget(new SettingsRoute())));
        var lossy = new DeferredNavigationRequestSerializer(new RouteTableBuilder()
            .Map("/products/{id}", c => new ProductRoute(c.Path("id")), f => f.Path("id", _ => "other"))
            .Build());
        Assert.Throws<InvalidOperationException>(() => lossy.Serialize(request));
        Assert.Throws<FormatException>(() => lossy.Deserialize(Snapshot));
    }

    [Fact]
    public void InvalidKeyTypesAndInvalidUnicodeOrNonFiniteValuesAreRejected()
    {
        Assert.Throws<ArgumentException>(() => Selection.WithPersistentKey(new RouteMetadataKey<object>("private")));
        Assert.Throws<ArgumentException>(() => Selection.WithPersistentKey(new RouteMetadataKey<int>("\ud800")));
        var key = new RouteMetadataKey<double>("number");
        var serializer = new DeferredNavigationRequestSerializer(Table,
            Selection.WithPersistentKey(key).WithPersistentKey(Campaign));
        var request = Serializer.Deserialize(Snapshot);
        Assert.Throws<InvalidOperationException>(() => serializer.Serialize(request.WithWindowId("\ud800")));
        Assert.Throws<InvalidOperationException>(() =>
            serializer.Serialize(request.WithMetadata(RouteMetadata.Empty.With(key, double.NaN))));
        Assert.Throws<InvalidOperationException>(() =>
            serializer.Serialize(request.WithMetadata(RouteMetadata.Empty.With(Campaign, "\ud800"))));
    }

    [Theory]
    [InlineData("\"version\":1", "\"version\":2")]
    [InlineData("\"version\":1", "\"version\":1,\"version\":1")]
    [InlineData("\"version\":1", "\"version\":1,\"extra\":1")]
    [InlineData("\"version\":1,", "")]
    [InlineData("Push", "3")]
    [InlineData("Push", "push")]
    [InlineData("Canonical", "private")]
    [InlineData("right", " ")]
    [InlineData("\"provider\":\"provider\"", "\"provider\":\"\"")]
    [InlineData("2025-", "private")]
    [InlineData("/products/42", "/products/42?campaign=private")]
    [InlineData("/products/42", "/products/42#private")]
    [InlineData("/products/42", "https://private/products/42")]
    [InlineData("/products/42", "/private")]
    [InlineData("int:step", "System.Private:step")]
    [InlineData("\"2\"", "\"private\"")]
    [InlineData("\"2\"", "\"02\"")]
    [InlineData("\"2\"", "null")]
    [InlineData("\"2\"", "2")]
    [InlineData("\"2\"", "\"2\",\"int:step\":\"3\"")]
    [InlineData("\"2\"", "{\"$type\":\"private\"}")]
    [InlineData("{", "private")]
    public void RejectsBadSnapshotsWithoutQuotingTheInput(string oldText, string newText)
    {
        var error = Assert.Throws<FormatException>(() => Serializer.Deserialize(Snapshot.Replace(oldText, newText)));
        Assert.Null(error.InnerException);
        // ToString() includes stack trace paths that can contain "private" even for a sanitized error.
        Assert.DoesNotContain("private", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NullArgumentsAreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new DeferredNavigationRequestSerializer(null!));
        Assert.Throws<ArgumentNullException>(() => Selection.WithPersistentKey<int>(null!));
        Assert.Throws<ArgumentNullException>(() => Serializer.Serialize(null!));
        Assert.Throws<ArgumentNullException>(() => Serializer.Deserialize(null!));
    }
}
