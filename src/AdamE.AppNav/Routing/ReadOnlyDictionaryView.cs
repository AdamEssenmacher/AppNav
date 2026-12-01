using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace AdamE.AppNav.Routing;

// The caller transfers ownership. The dictionary's own Keys and Values also expose it through ICollection.SyncRoot.
internal sealed class ReadOnlyDictionaryView<T>(Dictionary<string, T> items) : IReadOnlyDictionary<string, T>
{
    public int Count => items.Count;

    public T this[string key] => items[key];

    public IEnumerable<string> Keys => items.Select(static pair => pair.Key);

    public IEnumerable<T> Values => items.Select(static pair => pair.Value);

    public bool ContainsKey(string key) => items.ContainsKey(key);

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out T value) => items.TryGetValue(key, out value);

    public IEnumerator<KeyValuePair<string, T>> GetEnumerator() => items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
