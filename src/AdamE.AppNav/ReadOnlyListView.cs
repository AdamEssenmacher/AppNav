using System.Collections;

namespace AdamE.AppNav;

// Only read operations escape. The standard read-only wrappers also expose the underlying array or list as SyncRoot.
internal sealed class ReadOnlyListView<T>(IReadOnlyList<T> items) : IReadOnlyList<T>
{
    internal static ReadOnlyListView<T> Empty { get; } = new(Array.Empty<T>());

    public int Count => items.Count;

    public T this[int index] => items[index];

    public IEnumerator<T> GetEnumerator() => items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
