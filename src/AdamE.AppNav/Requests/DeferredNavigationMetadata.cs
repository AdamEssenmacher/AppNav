using System.Collections.Immutable;
using System.Text.Json;
using AdamE.AppNav.Routing;

namespace AdamE.AppNav.Requests;

/// <summary>
/// Selects which typed metadata keys can survive a deferred navigation snapshot. Unselected entries stay in
/// memory only. This selection is immutable and applies both when writing and when reading a snapshot.
/// </summary>
public sealed class DeferredNavigationMetadata
{
    private readonly ImmutableSortedDictionary<string, IKey> _keys;

    private DeferredNavigationMetadata(ImmutableSortedDictionary<string, IKey> keys)
    {
        _keys = keys;
    }

    /// <summary>
    /// Gets the default selection, which persists no metadata.
    /// </summary>
    public static DeferredNavigationMetadata Empty { get; } = new(
        ImmutableSortedDictionary.Create<string, IKey>(StringComparer.Ordinal));

    /// <summary>
    /// Returns a selection that also persists the given key. Repeating a key has no effect.
    /// </summary>
    /// <typeparam name="TValue">
    /// A built-in route scalar: string, bool, Guid, decimal, float, double or an integer from sbyte through ulong.
    /// </typeparam>
    /// <param name="key">The key to persist, identified by its exact name and value type.</param>
    /// <returns>The selection including the key. The original selection is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name contains a lone surrogate or the value type is unsupported.
    /// </exception>
    public DeferredNavigationMetadata WithPersistentKey<TValue>(RouteMetadataKey<TValue> key)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(key);
        string? type = RouteValueTypes.SupportedTypeName<TValue>();
        if (type is null || RouteText.ContainsLoneSurrogate(key.Name))
            throw new ArgumentException("A persistent key needs a built-in scalar type and a Unicode name.", nameof(key));

        string name = $"{type}:{key.Name}";
        return _keys.ContainsKey(name) ? this : new DeferredNavigationMetadata(_keys.Add(name, new Key<TValue>(key)));
    }

    internal void Write(Utf8JsonWriter writer, RouteMetadata metadata)
    {
        writer.WriteStartObject("metadata");
        foreach (var (name, key) in _keys)
        {
            if (key.GetText(metadata) is { } text)
                writer.WriteString(name, text);
        }

        writer.WriteEndObject();
    }

    internal RouteMetadata Read(JsonElement metadata)
    {
        var result = RouteMetadata.Empty;
        foreach (JsonProperty property in metadata.EnumerateObject())
        {
            string name = property.Name;
            string? text = property.Value.GetString();
            if (text is null)
                throw new FormatException();

            if (_keys.TryGetValue(name, out IKey? key))
                result = key.Restore(result, text);
            else if (!IsKnownKey(name))
                throw new FormatException();
        }

        return result;
    }

    // A previous version of an app may have persisted a key that the app no longer wants. Only the current
    // selection can supply a reader. The type label in the snapshot never selects a CLR type.
    private static bool IsKnownKey(string name)
    {
        int separator = name.IndexOf(':');
        return separator > 0 && separator < name.Length - 1 && name[..separator] is
            "string" or "bool" or "Guid" or "decimal" or "float" or "double" or
            "sbyte" or "byte" or "short" or "ushort" or "int" or "uint" or "long" or "ulong";
    }

    private interface IKey
    {
        string? GetText(RouteMetadata metadata);
        RouteMetadata Restore(RouteMetadata metadata, string text);
    }

    private sealed class Key<TValue>(RouteMetadataKey<TValue> key) : IKey
        where TValue : notnull
    {
        public string? GetText(RouteMetadata metadata)
        {
            if (!metadata.TryGet(key, out TValue? value))
                return null;

            if (!RouteConstraint.TryFormat(value, out string? text) || RouteText.ContainsLoneSurrogate(text))
                throw new InvalidOperationException("A persistent metadata value has no valid text.");
            return text;
        }

        public RouteMetadata Restore(RouteMetadata metadata, string text)
        {
            if (!RouteMatchContext.TryConvert<TValue>(text, out TValue? value)
                || !RouteConstraint.TryFormat(value, out string? canonical) || canonical != text)
                throw new FormatException();

            return metadata.With(key, value);
        }
    }
}
