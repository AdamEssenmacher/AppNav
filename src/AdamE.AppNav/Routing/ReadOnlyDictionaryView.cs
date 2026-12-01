using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace AdamE.AppNav.Routing;

// The caller transfers ownership. The dictionary's own Keys and Values also expose it through ICollection.SyncRoot.
internal sealed class ReadOnlyDictionaryView<T>(Dictionary<string, T> items) : IReadOnlyDictionary<string, T>
{
    public int Count => items.Count;

    public T this[string key] => items[key];

    internal IEqualityComparer<string> Comparer => items.Comparer;

    public IEnumerable<string> Keys => new KeyView(items.Keys);

    public IEnumerable<T> Values => items.Select(static pair => pair.Value);

    public bool ContainsKey(string key) => items.ContainsKey(key);

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out T value) => items.TryGetValue(key, out value);

    public IEnumerator<KeyValuePair<string, T>> GetEnumerator() => items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Enumerable.Contains delegates to ICollection<T>.Contains, preserving the dictionary's key comparison.
    private sealed class KeyView(Dictionary<string, T>.KeyCollection keys) : ICollection<string>
    {
        public int Count => keys.Count;

        public bool IsReadOnly => true;

        public bool Contains(string item) => keys.Contains(item);

        public void CopyTo(string[] array, int arrayIndex) => keys.CopyTo(array, arrayIndex);

        public IEnumerator<string> GetEnumerator() => keys.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        void ICollection<string>.Add(string item) => throw new NotSupportedException();

        bool ICollection<string>.Remove(string item) => throw new NotSupportedException();

        void ICollection<string>.Clear() => throw new NotSupportedException();
    }
}
