using System.Collections;

namespace Movez.Core.Library;

/// <summary>
/// An immutable list that compares by its elements, in order. Swift arrays are values, so a Swift
/// struct holding one is equal to another with the same elements; a C# record holding a
/// <c>List&lt;T&gt;</c> would compare the references instead. Every decoded collection is one of
/// these so the ported records keep Swift's <c>Hashable</c> meaning.
/// </summary>
public sealed class ValueList<T> : IReadOnlyList<T>, IEquatable<ValueList<T>>
{
    private readonly T[] items;

    public ValueList(IEnumerable<T> items)
    {
        this.items = [.. items];
    }

    public T this[int index] => items[index];

    public int Count => items.Length;

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

    public bool Equals(ValueList<T>? other) =>
        other is not null && items.SequenceEqual(other.items);

    public override bool Equals(object? obj) => obj is ValueList<T> other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in items)
        {
            hash.Add(item);
        }
        return hash.ToHashCode();
    }

    public static implicit operator ValueList<T>(T[] items) => new(items);
}
