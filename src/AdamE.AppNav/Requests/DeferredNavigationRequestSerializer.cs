using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AdamE.AppNav.Routing;

namespace AdamE.AppNav.Requests;

/// <summary>
/// Writes and reads a versioned JSON snapshot of a single deferred request. The target is a canonical relative
/// URI even for a typed request. Only the provider name survives from provenance.
/// </summary>
/// <remarks>
/// Use with trusted storage. A snapshot carries route values and the request source, and reading it runs the
/// application's route functions. The host is responsible for confidentiality, integrity and limits on input size.
/// </remarks>
public sealed class DeferredNavigationRequestSerializer
{
    private const int Version = 1;
    private readonly RouteTable _routes;
    private readonly DeferredNavigationMetadata _metadata;

    /// <summary>
    /// Creates a serializer for a route table and a selection of persistent metadata keys.
    /// </summary>
    /// <param name="routes">The table used for both matching and formatting.</param>
    /// <param name="metadata">Which keys to persist and restore. Null selects none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="routes"/> is null.</exception>
    public DeferredNavigationRequestSerializer(RouteTable routes, DeferredNavigationMetadata? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        _routes = routes;
        _metadata = metadata ?? DeferredNavigationMetadata.Empty;
    }

    /// <summary>
    /// Writes a snapshot. For a link the request's own metadata takes precedence over the matched query metadata.
    /// </summary>
    /// <param name="request">The request to keep.</param>
    /// <returns>A version 1 snapshot containing the formatted route, request fields and selected metadata.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The target cannot be matched or formatted, does not round trip, or a retained field has no valid text.
    /// </exception>
    /// <exception cref="ArgumentException">A route value cannot be formatted.</exception>
    /// <exception cref="Exception">An application route function or route equality throws.</exception>
    public string Serialize(RouterNavigationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        RouteMetadata metadata = request.Metadata;
        AppRoute? route = request.Route;
        if (route is null)
        {
            RouteMatchResult match = _routes.Match(request.Uri!);
            if (!match.IsSuccess)
                throw new InvalidOperationException("The deferred link does not match a route.");

            route = match.Route;
            metadata = metadata.WithMissingEntriesFrom(match.Metadata);
        }

        // Formatting the request here would put query metadata back in the target, bypassing the selection.
        string target = _routes.Format(route);
        if (!Uri.TryCreate(target, UriKind.Relative, out Uri? uri) || CanonicalRoute(uri) != route)
            throw new InvalidOperationException("The deferred route cannot be recovered from its formatted URI.");

        string? provider = request.Provenance?.Provider;
        if ((provider is not null && RouteText.ContainsLoneSurrogate(provider))
            || (request.WindowId is not null && RouteText.ContainsLoneSurrogate(request.WindowId)))
            throw new InvalidOperationException("The provider or window ID contains a lone surrogate.");

        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteNumber("version", Version);
        writer.WriteString("target", target);
        writer.WriteString("source", request.Source.ToString());
        writer.WriteString("disposition", request.Disposition.ToString());
        writer.WriteString("windowId", request.WindowId);
        writer.WriteString("timestamp", request.Timestamp.ToString("O", CultureInfo.InvariantCulture));
        writer.WriteString("provider", provider);
        _metadata.Write(writer, metadata);
        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Restores a request with a URI target, checking that the target is still canonical in this table.
    /// </summary>
    /// <param name="snapshot">A snapshot from trusted storage.</param>
    /// <returns>The request with only the metadata still selected for persistence.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    /// <exception cref="FormatException">
    /// The snapshot is malformed or unsupported, or the table cannot reproduce its target.
    /// </exception>
    /// <exception cref="Exception">An application route function throws outside the validation errors.</exception>
    public RouterNavigationRequest Deserialize(string snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        try
        {
            using var document = JsonDocument.Parse(snapshot, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 2,
            });
            JsonElement root = document.RootElement;
            if (root.GetPropertyCount() != 8 || root.GetProperty("version").GetInt32() != Version
                || !Uri.TryCreate(root.GetProperty("target").GetString(), UriKind.Relative, out Uri? target))
                throw new FormatException();

            string? provider = root.GetProperty("provider").GetString();
            var request = RouterNavigationRequest.FromUri(
                target,
                ReadName<NavigationRequestSource>(root.GetProperty("source")),
                _metadata.Read(root.GetProperty("metadata")),
                ReadName<RouterNavigationDisposition>(root.GetProperty("disposition")),
                root.GetProperty("windowId").GetString(),
                provider is null ? null : new NavigationRequestProvenance(provider),
                ReadTimestamp(root.GetProperty("timestamp")));

            if (CanonicalRoute(target) is null)
                throw new FormatException();
            return request;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or FormatException
            or InvalidOperationException or KeyNotFoundException)
        {
            // Parser errors can quote private input, including in their inner exceptions.
            throw new FormatException("The deferred request snapshot is invalid or unsupported.");
        }
    }

    private static DateTimeOffset ReadTimestamp(JsonElement element)
    {
        // ParseExact also accepts a missing offset and supplies the local one. Only accept what the writer emits.
        string? text = element.GetString();
        if (!DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp)
            || timestamp.ToString("O", CultureInfo.InvariantCulture) != text)
            throw new FormatException();
        return timestamp;
    }

    private static TEnum ReadName<TEnum>(JsonElement element)
        where TEnum : struct, Enum
    {
        string? name = element.GetString();
        if (!Enum.TryParse(name, out TEnum value) || Enum.GetName(value) != name)
            throw new FormatException();
        return value;
    }

    private AppRoute? CanonicalRoute(Uri uri)
    {
        RouteMatchResult match = _routes.Match(uri);
        return match.IsSuccess && match.Metadata.Count == 0 && _routes.Format(match.Route) == uri.OriginalString
            ? match.Route
            : null;
    }
}
