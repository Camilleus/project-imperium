using System;
using System.Collections.Generic;

namespace Imperium.Core.Entities;

/// <summary>
/// Dense table of struct rows indexed by <see cref="Id{TKind}"/>. IDs are allocated monotonically and never reused;
/// removed rows become tombstones. Iteration is always in ascending ID order.
/// </summary>
public sealed class Table<TKind, TRow>
    where TKind : struct
    where TRow : struct
{
    private TRow[] _rows = new TRow[16];
    private bool[] _alive = new bool[16];
    private int _lastId;
    private int _count;

    public int Count => _count;

    /// <summary>Highest ID ever allocated.</summary>
    public int LastAllocatedId => _lastId;

    public Id<TKind> Add(in TRow row)
    {
        int id = checked(_lastId + 1);
        if (id >= _rows.Length)
        {
            int size = _rows.Length * 2;
            Array.Resize(ref _rows, size);
            Array.Resize(ref _alive, size);
        }
        _lastId = id;
        _rows[id] = row;
        _alive[id] = true;
        _count++;
        return new Id<TKind>(id);
    }

    public bool IsAlive(Id<TKind> id) => id.Value > 0 && id.Value <= _lastId && _alive[id.Value];

    public ref TRow Get(Id<TKind> id)
    {
        if (!IsAlive(id)) throw new KeyNotFoundException($"{id} is not alive");
        return ref _rows[id.Value];
    }

    public void Remove(Id<TKind> id)
    {
        if (!IsAlive(id)) throw new KeyNotFoundException($"{id} is not alive");
        _alive[id.Value] = false;
        _rows[id.Value] = default;
        _count--;
    }

    public IEnumerable<Id<TKind>> AliveIds()
    {
        for (int i = 1; i <= _lastId; i++)
        {
            if (_alive[i]) yield return new Id<TKind>(i);
        }
    }
}
