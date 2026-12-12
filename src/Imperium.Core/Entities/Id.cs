using System;

namespace Imperium.Core.Entities;

/// <summary>Typed entity identifier. Value 0 is "none"; valid IDs start at 1 and are never reused.</summary>
public readonly record struct Id<TKind>(int Value) : IComparable<Id<TKind>>
    where TKind : struct
{
    public static readonly Id<TKind> None = default;

    public bool IsNone => Value == 0;

    public int CompareTo(Id<TKind> other) => Value.CompareTo(other.Value);

    public override string ToString() => $"{typeof(TKind).Name}#{Value}";
}
