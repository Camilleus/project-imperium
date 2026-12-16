using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Core.Hashing;
using Imperium.Core.Numerics;
using Imperium.Core.Random;
using Imperium.Sim.Economy;

namespace Imperium.Sim.Tests;

public class LedgerTests
{
    private static readonly AccountRef A = new(AccountKind.Cohort, 1);
    private static readonly AccountRef B = new(AccountKind.Company, 1);
    private static readonly AccountRef T = new(AccountKind.Treasury, 1);

    private static Ledger Open(params AccountRef[] accounts)
    {
        var ledger = new Ledger();
        foreach (AccountRef a in accounts) ledger.Open(a);
        return ledger;
    }

    private static ulong Hash(Ledger ledger)
    {
        var hasher = new StateHasher();
        ledger.AddTo(ref hasher);
        return hasher.Value;
    }

    [Fact]
    public void Transfer_MovesMoney_AndConservesTheTotal()
    {
        Ledger l = Open(A, B);
        l.Mint(A, Money.FromUnits(100), MintCategory.InitialEndowment);
        l.Transfer(A, B, Money.FromUnits(30), TransferCategory.Wage);
        Assert.Equal(Money.FromUnits(70), l.Balance(A));
        Assert.Equal(Money.FromUnits(30), l.Balance(B));
        Assert.Equal(Money.FromUnits(100), l.TotalMoney());
        Assert.Empty(l.Verify());
    }

    [Fact]
    public void Mint_IsTheOnlyWayToCreateMoney_AndIsRecordedWithItsCategory()
    {
        Ledger l = Open(T);
        l.BeginTick(7);
        l.Mint(T, Money.FromUnits(5), MintCategory.TaxPlaceholder);
        LedgerEntry entry = Assert.Single(l.Entries);
        Assert.Equal((7L, EntryKind.Mint, T, Money.FromUnits(5), (int)MintCategory.TaxPlaceholder), (entry.Tick, entry.Kind, entry.To, entry.Money, entry.Category));
        Assert.Equal(Money.FromUnits(5), l.TotalMinted);
        l.Burn(T, Money.FromUnits(2), BurnCategory.Sunk);
        Assert.Equal(Money.FromUnits(3), l.TotalMoney());
        Assert.Equal(l.TotalMoney(), l.TotalMinted - l.TotalBurned);
    }

    [Fact]
    public void InvalidMoneyOperations_Throw_AndChangeNothing()
    {
        Ledger l = Open(A, B);
        l.Mint(A, Money.FromUnits(10), MintCategory.InitialEndowment);
        ulong before = Hash(l);
        Assert.Throws<InvalidOperationException>(() => l.Transfer(A, B, Money.FromUnits(11), TransferCategory.Purchase));
        Assert.Throws<InvalidOperationException>(() => l.Transfer(A, A, Money.FromUnits(1), TransferCategory.Purchase));
        Assert.Throws<InvalidOperationException>(() => l.Transfer(A, new AccountRef(AccountKind.Company, 9), Money.FromUnits(1), TransferCategory.Purchase));
        Assert.Throws<InvalidOperationException>(() => l.Burn(A, Money.FromUnits(11), BurnCategory.Sunk));
        Assert.Throws<ArgumentOutOfRangeException>(() => l.Transfer(A, B, Money.Zero, TransferCategory.Purchase));
        Assert.Throws<ArgumentOutOfRangeException>(() => l.Transfer(A, B, new Money(-1), TransferCategory.Purchase));
        Assert.Throws<ArgumentOutOfRangeException>(() => l.Mint(A, Money.Zero, MintCategory.TaxPlaceholder));
        Assert.Throws<ArgumentOutOfRangeException>(() => l.Mint(A, Money.FromUnits(1), (MintCategory)99));
        Assert.Throws<InvalidOperationException>(() => l.Open(A));
        Assert.Equal(before, Hash(l));
    }

    [Fact]
    public void Goods_AreCreatedOnlyByProduce_AndDestroyedOnlyByConsume()
    {
        Ledger l = Open(A, B);
        l.Produce(B, 3, Quantity.FromUnits(10));
        l.Move(B, A, 3, Quantity.FromUnits(4));
        l.Consume(A, 3, Quantity.FromUnits(1), GoodsReason.Household);
        l.Consume(B, 3, Quantity.FromUnits(2), GoodsReason.Decay);
        Assert.Equal(Quantity.FromUnits(3), l.Stock(A, 3));
        Assert.Equal(Quantity.FromUnits(4), l.Stock(B, 3));
        Assert.Equal(Quantity.FromUnits(7), l.TotalStock(3));
        Assert.Equal(l.Produced(3) - l.Consumed(3), l.TotalStock(3));
        Assert.Empty(l.Verify());
    }

    [Fact]
    public void InvalidGoodsOperations_Throw()
    {
        Ledger l = Open(A, B);
        l.Produce(A, 1, Quantity.FromUnits(2));
        Assert.Throws<InvalidOperationException>(() => l.Consume(A, 1, Quantity.FromUnits(3), GoodsReason.Household));
        Assert.Throws<InvalidOperationException>(() => l.Move(A, B, 1, Quantity.FromUnits(3)));
        Assert.Throws<InvalidOperationException>(() => l.Move(A, A, 1, Quantity.FromUnits(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => l.Consume(A, 1, Quantity.FromUnits(1), GoodsReason.Production));
        Assert.Throws<ArgumentOutOfRangeException>(() => l.Produce(A, 1, Quantity.Zero));
        Assert.Throws<InvalidOperationException>(() => l.Produce(new AccountRef(AccountKind.Company, 5), 1, Quantity.FromUnits(1)));
    }

    [Fact]
    public void Journal_IsClearedPerTick_AndRecordsEveryPosting()
    {
        Ledger l = Open(A, B);
        l.BeginTick(1);
        l.Mint(A, Money.FromUnits(9), MintCategory.InitialEndowment);
        l.Transfer(A, B, Money.FromUnits(4), TransferCategory.Wage);
        l.Produce(B, 2, Quantity.FromUnits(3));
        Assert.Equal(new[] { EntryKind.Mint, EntryKind.Transfer, EntryKind.Produce }, l.Entries.Select(e => e.Kind));
        l.BeginTick(2);
        Assert.Empty(l.Entries);
    }

    [Fact]
    public void Hash_ReflectsEveryStateChange_AndNotZeroStockRows()
    {
        Ledger a = Open(A, B);
        Ledger b = Open(A, B);
        Assert.Equal(Hash(a), Hash(b));
        a.Mint(A, Money.FromUnits(1), MintCategory.InitialEndowment);
        Assert.NotEqual(Hash(a), Hash(b));
        b.Mint(A, Money.FromUnits(1), MintCategory.InitialEndowment);
        Assert.Equal(Hash(a), Hash(b));
        a.Transfer(A, B, Money.FromUnits(1), TransferCategory.Wage);
        Assert.NotEqual(Hash(a), Hash(b));

        Ledger c = Open(A, B);
        Ledger d = Open(A, B);
        c.Produce(A, 1, Quantity.FromUnits(2));
        d.Produce(B, 1, Quantity.FromUnits(2));
        Assert.NotEqual(Hash(c), Hash(d));
    }

    [Fact]
    public void Hash_DoesNotDependOnAccountOpeningOrder()
    {
        var x = new Ledger();
        x.Open(A);
        x.Open(B);
        var y = new Ledger();
        y.Open(B);
        y.Open(A);
        Assert.Equal(Hash(x), Hash(y));
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    [InlineData(42UL)]
    [InlineData(1234567UL)]
    public void RandomOperationSequences_KeepEveryConservationIdentity(ulong seed)
    {
        const int Accounts = 6;
        const int Goods = 4;
        var ledger = new Ledger();
        AccountRef[] refs = Enumerable.Range(1, Accounts).Select(i => new AccountRef((AccountKind)(1 + i % 3), i)).ToArray();
        foreach (AccountRef r in refs) ledger.Open(r);

        for (long tick = 0; tick < 300; tick++)
        {
            ledger.BeginTick(tick);
            Rng rng = Rng.Derive(seed, 9_001, tick, 0);
            Money before = ledger.TotalMoney();
            Money mintedBefore = ledger.TotalMinted;
            Money burnedBefore = ledger.TotalBurned;
            var goodsBefore = Enumerable.Range(0, Goods).Select(g => ledger.TotalStock(g)).ToArray();
            var producedBefore = Enumerable.Range(0, Goods).Select(g => ledger.Produced(g)).ToArray();
            var consumedBefore = Enumerable.Range(0, Goods).Select(g => ledger.Consumed(g)).ToArray();

            for (int op = 0; op < 20; op++)
            {
                AccountRef x = refs[rng.NextInt(Accounts)];
                AccountRef y = refs[rng.NextInt(Accounts)];
                int good = rng.NextInt(Goods);
                long amount = 1 + rng.NextInt(5000);
                switch (rng.NextInt(6))
                {
                    case 0: ledger.Mint(x, new Money(amount), MintCategory.TaxPlaceholder); break;
                    case 1: if (ledger.Balance(x).Milli > 0) ledger.Burn(x, new Money(Math.Min(amount, ledger.Balance(x).Milli)), BurnCategory.Sunk); break;
                    case 2: if (x != y && ledger.Balance(x).Milli > 0) ledger.Transfer(x, y, new Money(Math.Min(amount, ledger.Balance(x).Milli)), TransferCategory.Purchase); break;
                    case 3: ledger.Produce(x, good, new Quantity(amount)); break;
                    case 4: if (ledger.Stock(x, good).Milli > 0) ledger.Consume(x, good, new Quantity(Math.Min(amount, ledger.Stock(x, good).Milli)), GoodsReason.Household); break;
                    default: if (x != y && ledger.Stock(x, good).Milli > 0) ledger.Move(x, y, good, new Quantity(Math.Min(amount, ledger.Stock(x, good).Milli))); break;
                }
            }

            Assert.Empty(ledger.Verify());
            Money minted = ledger.Entries.Where(e => e.Kind == EntryKind.Mint).Aggregate(Money.Zero, (s, e) => s + e.Money);
            Money burned = ledger.Entries.Where(e => e.Kind == EntryKind.Burn).Aggregate(Money.Zero, (s, e) => s + e.Money);
            Assert.Equal(before + minted - burned, ledger.TotalMoney());
            Assert.Equal(mintedBefore + minted, ledger.TotalMinted);
            Assert.Equal(burnedBefore + burned, ledger.TotalBurned);
            for (int g = 0; g < Goods; g++)
            {
                Quantity produced = ledger.Entries.Where(e => e.Kind == EntryKind.Produce && e.Good == g).Aggregate(Quantity.Zero, (s, e) => s + e.Quantity);
                Quantity consumed = ledger.Entries.Where(e => e.Kind == EntryKind.Consume && e.Good == g).Aggregate(Quantity.Zero, (s, e) => s + e.Quantity);
                Assert.Equal(goodsBefore[g] + produced - consumed, ledger.TotalStock(g));
                Assert.Equal(producedBefore[g] + produced, ledger.Produced(g));
                Assert.Equal(consumedBefore[g] + consumed, ledger.Consumed(g));
            }
        }
    }
}

public class EconomyAuditTests
{
    private static Money TotalCash(Simulation sim) =>
        sim.Countries().Aggregate(Money.Zero, (sum, country) => sum + country.Treasury)
        + sim.Economy.Cohorts.Aggregate(Money.Zero, (sum, cohort) => sum + cohort.Cash)
        + sim.Economy.Companies.Aggregate(Money.Zero, (sum, company) => sum + company.Cash);

    [Theory]
    [InlineData(1UL)]
    [InlineData(42UL)]
    [InlineData(777UL)]
    public void Money_IsOnlyMintedAtSeeding_AndStaysEqualToIssuance(ulong seed)
    {
        Simulation sim = Simulation.Create(new WorldParams(seed, 4, ImmutableArray.Create(1)));
        EconomyAudit start = sim.Audit;
        Assert.Empty(start.Violations);
        Assert.Equal(start.TotalMoney, start.Minted - start.Burned);
        Assert.Equal(TotalCash(sim), start.TotalMoney);

        for (int tick = 0; tick < 400; tick++)
        {
            EconomyAudit before = sim.Audit;
            sim.RunTick(tick == 10 ? new SimInput[] { new SetTaxRateCommand(1, 1, 2500) } : Array.Empty<SimInput>());
            EconomyAudit after = sim.Audit;
            Assert.Empty(after.Violations);
            Assert.Equal(before.Minted, after.Minted);
            Assert.Equal(before.TotalMoney, after.TotalMoney);
            Assert.Equal(Money.Zero, after.Burned - before.Burned);
        }
        Assert.Equal(TotalCash(sim), sim.Audit.TotalMoney);
    }

    [Fact]
    public void Treasuries_ReceiveWithheldTaxWithoutIssuance()
    {
        Simulation sim = Simulation.Create(new WorldParams(42, 3, ImmutableArray.Create(1)));
        Money t0 = sim.Countries()[0].Treasury;
        Money minted = sim.Audit.Minted;
        sim.RunTick(Array.Empty<SimInput>());
        Assert.True(sim.Countries()[0].Treasury > t0);
        Assert.Equal(minted, sim.Audit.Minted);
        Assert.Equal(sim.Audit.TotalMoney, TotalCash(sim));
    }
}
