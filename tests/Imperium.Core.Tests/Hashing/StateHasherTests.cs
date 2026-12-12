using Imperium.Core.Hashing;
using Imperium.Core.Numerics;

namespace Imperium.Core.Tests.Hashing;

/// <summary>Reference values come from tools/reference/statehasher_reference.py. Changing them breaks save/replay hash compatibility.</summary>
public class StateHasherTests
{
    [Fact]
    public void Empty_IsFnvOffsetBasis()
    {
        Assert.Equal(0xCBF29CE484222325UL, new StateHasher().Value);
    }

    [Theory]
    [InlineData(new ulong[] { 0 }, 0x93618fa3290064b0UL)]
    [InlineData(new ulong[] { 1 }, 0x1d8cd623d25a5b96UL)]
    [InlineData(new ulong[] { 1, 2, 3 }, 0xdf50adb6c1e9093bUL)]
    [InlineData(new ulong[] { 3, 2, 1 }, 0xb743920583baf688UL)]
    [InlineData(new ulong[] { ulong.MaxValue }, 0x1c140d6c32f391c4UL)]
    public void Add_UInt64_MatchesIndependentReference(ulong[] values, ulong expected)
    {
        var h = new StateHasher();
        foreach (ulong v in values) h.Add(v);
        Assert.Equal(expected, h.Value);
    }

    [Fact]
    public void Add_IsOrderSensitive()
    {
        var a = new StateHasher();
        a.Add(1UL);
        a.Add(2UL);
        var b = new StateHasher();
        b.Add(2UL);
        b.Add(1UL);
        Assert.NotEqual(a.Value, b.Value);
    }

    [Fact]
    public void Add_ZeroChangesTheHash()
    {
        var h = new StateHasher();
        ulong before = h.Value;
        h.Add(0UL);
        Assert.NotEqual(before, h.Value);
    }

    [Fact]
    public void Add_Overloads_DefineTheirEncoding()
    {
        var l = new StateHasher();
        l.Add(-1L);
        Assert.Equal(0x1c140d6c32f391c4UL, l.Value);

        var i = new StateHasher();
        i.Add(-1);
        Assert.Equal(0xf3cad5d8c800622bUL, i.Value);

        var f = new StateHasher();
        f.Add(Fixed.One);
        Assert.Equal(0x870f180fa8f37a28UL, f.Value);
    }

    /// <summary>
    /// Pinned: int is zero-extended through uint, long is sign-extended, so Add(-1) != Add(-1L) while Add(1) == Add(1L).
    /// Callers must pick the overload deliberately; the choice is part of the hash contract.
    /// </summary>
    [Fact]
    public void IntAndLongOverloads_AgreeForNonNegative_ButDifferForNegative()
    {
        var a = new StateHasher();
        a.Add(7);
        var b = new StateHasher();
        b.Add(7L);
        Assert.Equal(a.Value, b.Value);

        var c = new StateHasher();
        c.Add(-7);
        var d = new StateHasher();
        d.Add(-7L);
        Assert.NotEqual(c.Value, d.Value);
    }

    [Fact]
    public void Fixed_Money_Quantity_HashTheirRawValue_WithoutTypeTag()
    {
        var expected = new StateHasher();
        expected.Add(5000L);
        var f = new StateHasher();
        f.Add(new Fixed(5000));
        var m = new StateHasher();
        m.Add(new Money(5000));
        var q = new StateHasher();
        q.Add(new Quantity(5000));
        Assert.Equal(expected.Value, f.Value);
        Assert.Equal(expected.Value, m.Value);
        Assert.Equal(expected.Value, q.Value);
    }

    [Fact]
    public void DefaultStruct_DiffersFromConstructedHasher_KnownHazard()
    {
        StateHasher viaDefault = default;
        viaDefault.Add(1UL);
        Assert.Equal(0xf4c98fd68f5581faUL, viaDefault.Value);
        var constructed = new StateHasher();
        constructed.Add(1UL);
        Assert.NotEqual(viaDefault.Value, constructed.Value);
    }

    [Fact]
    public void Copy_ForksState()
    {
        var a = new StateHasher();
        a.Add(1UL);
        StateHasher b = a;
        b.Add(2UL);
        Assert.NotEqual(a.Value, b.Value);
        a.Add(2UL);
        Assert.Equal(a.Value, b.Value);
    }

    [Fact]
    public void LongSequence_IsStableAndHasNoTrivialCollisions()
    {
        var seen = new System.Collections.Generic.HashSet<ulong>();
        var h = new StateHasher();
        for (ulong i = 0; i < 20_000; i++)
        {
            h.Add(i);
            Assert.True(seen.Add(h.Value));
        }
        var again = new StateHasher();
        for (ulong i = 0; i < 20_000; i++) again.Add(i);
        Assert.Equal(h.Value, again.Value);
    }
}
