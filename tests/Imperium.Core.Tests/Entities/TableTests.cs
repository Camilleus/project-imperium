using System;
using System.Collections.Generic;
using System.Linq;
using Imperium.Core.Entities;

namespace Imperium.Core.Tests.Entities;

public class TableTests
{
    private struct Kind { }

    private struct OtherKind { }

    private struct Row
    {
        public int A;
        public long B;
    }

    private static Table<Kind, Row> NewTable() => new();

    [Fact]
    public void Id_NoneIsDefaultAndZero()
    {
        Assert.True(Id<Kind>.None.IsNone);
        Assert.True(default(Id<Kind>).IsNone);
        Assert.False(new Id<Kind>(1).IsNone);
        Assert.False(new Id<Kind>(-1).IsNone);
        Assert.Equal(0, Id<Kind>.None.Value);
    }

    [Fact]
    public void Id_EqualityOrderingAndText()
    {
        Assert.Equal(new Id<Kind>(3), new Id<Kind>(3));
        Assert.NotEqual(new Id<Kind>(3), new Id<Kind>(4));
        Assert.True(new Id<Kind>(3).CompareTo(new Id<Kind>(4)) < 0);
        Assert.Equal("Kind#7", new Id<Kind>(7).ToString());
        Assert.Equal("OtherKind#7", new Id<OtherKind>(7).ToString());
    }

    [Fact]
    public void Add_AllocatesSequentialIdsFromOne()
    {
        Table<Kind, Row> t = NewTable();
        Assert.Equal(0, t.Count);
        Assert.Equal(0, t.LastAllocatedId);
        for (int i = 1; i <= 100; i++)
        {
            Id<Kind> id = t.Add(new Row { A = i });
            Assert.Equal(i, id.Value);
            Assert.Equal(i, t.Count);
            Assert.Equal(i, t.LastAllocatedId);
        }
    }

    [Fact]
    public void Add_GrowthAcrossManyResizes_PreservesAllRows()
    {
        Table<Kind, Row> t = NewTable();
        for (int i = 1; i <= 5000; i++) t.Add(new Row { A = i, B = i * 3L });
        for (int i = 1; i <= 5000; i++)
        {
            ref Row r = ref t.Get(new Id<Kind>(i));
            Assert.Equal(i, r.A);
            Assert.Equal(i * 3L, r.B);
        }
    }

    [Fact]
    public void Get_ReturnsWritableReference()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> id = t.Add(new Row { A = 1 });
        t.Get(id).A = 99;
        Assert.Equal(99, t.Get(id).A);
    }

    [Fact]
    public void Add_CopiesTheRow()
    {
        Table<Kind, Row> t = NewTable();
        var row = new Row { A = 5 };
        Id<Kind> id = t.Add(row);
        row.A = 6;
        Assert.Equal(5, t.Get(id).A);
    }

    [Fact]
    public void Remove_CreatesTombstone_IdsAreNeverReused()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> a = t.Add(new Row { A = 1 });
        Id<Kind> b = t.Add(new Row { A = 2 });
        t.Remove(a);
        Assert.False(t.IsAlive(a));
        Assert.True(t.IsAlive(b));
        Assert.Equal(1, t.Count);
        Assert.Equal(2, t.LastAllocatedId);
        Id<Kind> c = t.Add(new Row { A = 3 });
        Assert.Equal(3, c.Value);
        Assert.False(t.IsAlive(a));
    }

    [Fact]
    public void Remove_ClearsRowData()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> id = t.Add(new Row { A = 7, B = 8 });
        t.Remove(id);
        Assert.Throws<KeyNotFoundException>(() => t.Get(id));
    }

    [Fact]
    public void IsAlive_RejectsNoneNegativeAndUnallocatedIds()
    {
        Table<Kind, Row> t = NewTable();
        t.Add(new Row());
        Assert.False(t.IsAlive(Id<Kind>.None));
        Assert.False(t.IsAlive(new Id<Kind>(-5)));
        Assert.False(t.IsAlive(new Id<Kind>(2)));
        Assert.False(t.IsAlive(new Id<Kind>(int.MaxValue)));
        Assert.False(t.IsAlive(new Id<Kind>(int.MinValue)));
    }

    [Fact]
    public void GetAndRemove_OnDeadId_Throw()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> id = t.Add(new Row());
        t.Remove(id);
        Assert.Throws<KeyNotFoundException>(() => t.Get(id));
        Assert.Throws<KeyNotFoundException>(() => t.Remove(id));
        Assert.Throws<KeyNotFoundException>(() => t.Get(Id<Kind>.None));
        Assert.Throws<KeyNotFoundException>(() => t.Remove(new Id<Kind>(1000)));
    }

    [Fact]
    public void AliveIds_AreAscending_AndSkipTombstones()
    {
        Table<Kind, Row> t = NewTable();
        var ids = Enumerable.Range(0, 40).Select(_ => t.Add(new Row())).ToList();
        foreach (int i in new[] { 0, 5, 6, 39, 20 }) t.Remove(ids[i]);
        int[] alive = t.AliveIds().Select(id => id.Value).ToArray();
        Assert.Equal(alive.OrderBy(x => x).ToArray(), alive);
        Assert.Equal(35, alive.Length);
        Assert.DoesNotContain(1, alive);
        Assert.DoesNotContain(40, alive);
        Assert.Equal(t.Count, alive.Length);
    }

    [Fact]
    public void AliveIds_OnEmptyTable_IsEmpty()
    {
        Assert.Empty(NewTable().AliveIds());
    }

    [Fact]
    public void AliveIds_IncludesRowsAddedDuringEnumeration_CurrentBehavior()
    {
        Table<Kind, Row> t = NewTable();
        t.Add(new Row());
        t.Add(new Row());
        var seen = new List<int>();
        foreach (Id<Kind> id in t.AliveIds())
        {
            seen.Add(id.Value);
            if (id.Value == 1) t.Add(new Row());
        }
        Assert.Equal(new[] { 1, 2, 3 }, seen);
    }

    /// <summary>
    /// Open decision #4: <c>Get</c> returns a ref into the backing array. After a growth resize the old ref points to a stale array,
    /// so writes through it are silently lost. Pinned to document the hazard; no API change was made.
    /// </summary>
    [Fact]
    public void RefObtainedBeforeGrowth_IsStaleAfterResize_KnownHazard()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> first = t.Add(new Row { A = 1 });
        ref Row stale = ref t.Get(first);
        for (int i = 0; i < 100; i++) t.Add(new Row());
        stale.A = 12345;
        Assert.Equal(1, t.Get(first).A);
    }

    [Fact]
    public void RefObtainedBeforeAddWithoutGrowth_RemainsValid()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> first = t.Add(new Row { A = 1 });
        ref Row r = ref t.Get(first);
        t.Add(new Row());
        r.A = 5;
        Assert.Equal(5, t.Get(first).A);
    }

    [Fact]
    public void SameOperationSequence_ProducesIdenticalIdsAndOrder()
    {
        static int[] Run()
        {
            Table<Kind, Row> t = NewTable();
            var ids = new List<Id<Kind>>();
            for (int i = 0; i < 300; i++)
            {
                ids.Add(t.Add(new Row { A = i }));
                if (i % 3 == 0) t.Remove(ids[i]);
            }
            return t.AliveIds().Select(id => id.Value).ToArray();
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void RemovingTheLastAllocatedId_DoesNotMakeItReusable()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> first = t.Add(new Row { A = 1 });
        Id<Kind> last = t.Add(new Row { A = 2 });
        t.Remove(last);
        Assert.Equal(2, t.LastAllocatedId);
        Id<Kind> next = t.Add(new Row { A = 3 });
        Assert.Equal(3, next.Value);
        Assert.False(t.IsAlive(last));
        Assert.True(t.IsAlive(first));
        Assert.True(t.IsAlive(next));
    }

    [Fact]
    public void RemovingEveryRow_ThenAdding_ContinuesTheSequence()
    {
        Table<Kind, Row> t = NewTable();
        var ids = Enumerable.Range(0, 5).Select(_ => t.Add(new Row())).ToList();
        foreach (Id<Kind> id in ids) t.Remove(id);
        Assert.Equal(0, t.Count);
        Assert.Equal(5, t.LastAllocatedId);
        Assert.Equal(6, t.Add(new Row()).Value);
        Assert.Equal(new[] { 6 }, t.AliveIds().Select(i => i.Value).ToArray());
    }

    [Fact]
    public void AllocatedIds_AreStrictlyIncreasing_UnderInterleavedAddAndRemove()
    {
        Table<Kind, Row> t = NewTable();
        var seen = new HashSet<int>();
        int previous = 0;
        for (int i = 0; i < 2000; i++)
        {
            Id<Kind> id = t.Add(new Row { A = i });
            Assert.True(id.Value > previous);
            Assert.True(seen.Add(id.Value));
            previous = id.Value;
            if (i % 2 == 0) t.Remove(id);
            if (i % 7 == 0 && i > 10) previous = Math.Max(previous, t.LastAllocatedId);
        }
        Assert.Equal(2000, t.LastAllocatedId);
    }

    /// <summary>The only public way to observe the backing array is a ref held across <c>Remove</c>; it must see a cleared row.</summary>
    [Fact]
    public void Remove_ClearsTheStoredRow()
    {
        Table<Kind, Row> t = NewTable();
        Id<Kind> id = t.Add(new Row { A = 7, B = 8 });
        ref Row observer = ref t.Get(id);
        t.Remove(id);
        Assert.Equal(0, observer.A);
        Assert.Equal(0L, observer.B);
    }
}
