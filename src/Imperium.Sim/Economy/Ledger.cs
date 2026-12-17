using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Core.Hashing;
using Imperium.Core.Numerics;

namespace Imperium.Sim.Economy;

public enum AccountKind
{
    Treasury = 1,
    Cohort = 2,
    Company = 3,
}

/// <summary>A holder of money and goods. Ownership of an account is a ledger fact; command authority is a controller grant and lives elsewhere.</summary>
public readonly record struct AccountRef(AccountKind Kind, int Id) : IComparable<AccountRef>
{
    public int CompareTo(AccountRef other)
    {
        int byKind = Kind.CompareTo(other.Kind);
        return byKind != 0 ? byKind : Id.CompareTo(other.Id);
    }
}

/// <summary>Why money was created. Every issuance names one.</summary>
public enum MintCategory
{
    InitialEndowment = 1,
    TaxPlaceholder = 2,
}

public enum BurnCategory
{
    Sunk = 1,
}

/// <summary>Why money moved between accounts. A transfer never changes total money.</summary>
public enum TransferCategory
{
    Wage = 1,
    Purchase = 2,
    Dividend = 3,
    Tax = 4,
    PublicSpending = 5,
    CapitalInjection = 6,
    GovernmentPurchase = 7,
}

/// <summary>Why goods appeared or disappeared. <see cref="Production"/> is the only reason goods are created.</summary>
public enum GoodsReason
{
    Production = 1,
    InputUse = 2,
    Household = 3,
    Decay = 4,
}

public enum EntryKind
{
    Mint = 1,
    Burn = 2,
    Transfer = 3,
    Produce = 4,
    Consume = 5,
    Move = 6,
}

/// <summary>One immutable posting. <see cref="Category"/> is the numeric value of the category enum matching <see cref="Kind"/>.</summary>
public readonly record struct LedgerEntry(long Tick, EntryKind Kind, AccountRef From, AccountRef To, int Good, Money Money, Quantity Quantity, int Category);

/// <summary>
/// The only place balances and inventories change. Money moves by <see cref="Transfer"/>; it is created only by <see cref="Mint"/> and
/// destroyed only by <see cref="Burn"/>. Goods are created only by <see cref="Produce"/> and destroyed only by <see cref="Consume"/>;
/// <see cref="Move"/> relocates them. Violations throw: they are programming errors, not game situations.
/// </summary>
public sealed class Ledger
{
    private readonly List<AccountRow> _accounts = new();
    private readonly List<StockRow> _stocks = new();
    private readonly List<GoodTotals> _goods = new();
    private readonly List<LedgerEntry> _entries = new();
    private long _tick;
    private Money _minted;
    private Money _burned;

    /// <summary>Entries posted since the last <see cref="BeginTick"/>, in posting order.</summary>
    public IReadOnlyList<LedgerEntry> Entries => _entries;

    public Money TotalMinted => _minted;

    public Money TotalBurned => _burned;

    public void BeginTick(long tick)
    {
        _tick = tick;
        _entries.Clear();
    }

    public void Open(AccountRef account)
    {
        int index = _accounts.BinarySearch(new AccountRow(account, Money.Zero));
        if (index >= 0) throw new InvalidOperationException($"Account {account} already exists");
        _accounts.Insert(~index, new AccountRow(account, Money.Zero));
    }

    public bool Exists(AccountRef account) => _accounts.BinarySearch(new AccountRow(account, Money.Zero)) >= 0;

    public Money Balance(AccountRef account) => _accounts[Find(account)].Balance;

    /// <summary>Sum of all balances, computed from scratch.</summary>
    public Money TotalMoney()
    {
        Money total = Money.Zero;
        foreach (AccountRow row in _accounts) total += row.Balance;
        return total;
    }

    public void Mint(AccountRef to, Money amount, MintCategory category)
    {
        RequirePositive(amount);
        if (!Enum.IsDefined(category)) throw new ArgumentOutOfRangeException(nameof(category));
        int index = Find(to);
        _accounts[index] = _accounts[index] with { Balance = _accounts[index].Balance + amount };
        _minted += amount;
        Post(EntryKind.Mint, default, to, 0, amount, Quantity.Zero, (int)category);
    }

    public void Burn(AccountRef from, Money amount, BurnCategory category)
    {
        RequirePositive(amount);
        if (!Enum.IsDefined(category)) throw new ArgumentOutOfRangeException(nameof(category));
        int index = Find(from);
        if (_accounts[index].Balance < amount) throw new InvalidOperationException($"Account {from} cannot burn {amount}");
        _accounts[index] = _accounts[index] with { Balance = _accounts[index].Balance - amount };
        _burned += amount;
        Post(EntryKind.Burn, from, default, 0, amount, Quantity.Zero, (int)category);
    }

    public void Transfer(AccountRef from, AccountRef to, Money amount, TransferCategory category)
    {
        RequirePositive(amount);
        if (!Enum.IsDefined(category)) throw new ArgumentOutOfRangeException(nameof(category));
        if (from == to) throw new InvalidOperationException("Transfer to the same account");
        int fromIndex = Find(from);
        int toIndex = Find(to);
        if (_accounts[fromIndex].Balance < amount) throw new InvalidOperationException($"Account {from} cannot pay {amount}");
        _accounts[fromIndex] = _accounts[fromIndex] with { Balance = _accounts[fromIndex].Balance - amount };
        _accounts[toIndex] = _accounts[toIndex] with { Balance = _accounts[toIndex].Balance + amount };
        Post(EntryKind.Transfer, from, to, 0, amount, Quantity.Zero, (int)category);
    }

    public Quantity Stock(AccountRef holder, int good)
    {
        int index = _stocks.BinarySearch(new StockRow(holder, good, Quantity.Zero));
        return index >= 0 ? _stocks[index].Amount : Quantity.Zero;
    }

    public void Produce(AccountRef holder, int good, Quantity amount)
    {
        RequirePositive(amount);
        Find(holder);
        AddStock(holder, good, amount);
        int g = GoodIndex(good);
        _goods[g] = _goods[g] with { Produced = _goods[g].Produced + amount };
        Post(EntryKind.Produce, default, holder, good, Money.Zero, amount, (int)GoodsReason.Production);
    }

    public void Consume(AccountRef holder, int good, Quantity amount, GoodsReason reason)
    {
        RequirePositive(amount);
        if (reason == GoodsReason.Production || !Enum.IsDefined(reason)) throw new ArgumentOutOfRangeException(nameof(reason));
        Find(holder);
        if (Stock(holder, good) < amount) throw new InvalidOperationException($"Account {holder} cannot consume {amount} of good {good}");
        AddStock(holder, good, -amount);
        int g = GoodIndex(good);
        _goods[g] = _goods[g] with { Consumed = _goods[g].Consumed + amount };
        Post(EntryKind.Consume, holder, default, good, Money.Zero, amount, (int)reason);
    }

    public void Move(AccountRef from, AccountRef to, int good, Quantity amount)
    {
        RequirePositive(amount);
        if (from == to) throw new InvalidOperationException("Move to the same account");
        Find(from);
        Find(to);
        if (Stock(from, good) < amount) throw new InvalidOperationException($"Account {from} cannot move {amount} of good {good}");
        AddStock(from, good, -amount);
        AddStock(to, good, amount);
        Post(EntryKind.Move, from, to, good, Money.Zero, amount, 0);
    }

    /// <summary>Recomputes every conservation identity from scratch. Empty means consistent.</summary>
    public ImmutableArray<string> Verify()
    {
        ImmutableArray<string>.Builder issues = ImmutableArray.CreateBuilder<string>();
        foreach (AccountRow row in _accounts)
        {
            if (row.Balance < Money.Zero) issues.Add($"negative balance {row.Account}");
        }
        if (TotalMoney() != _minted - _burned) issues.Add($"money {TotalMoney()} != minted {_minted} - burned {_burned}");
        foreach (GoodTotals totals in _goods)
        {
            Quantity sum = Quantity.Zero;
            foreach (StockRow stock in _stocks)
            {
                if (stock.Good != totals.Good) continue;
                if (stock.Amount < Quantity.Zero) issues.Add($"negative stock {stock.Holder} good {stock.Good}");
                sum += stock.Amount;
            }
            if (sum != totals.Produced - totals.Consumed) issues.Add($"good {totals.Good}: stock {sum} != produced {totals.Produced} - consumed {totals.Consumed}");
        }
        foreach (StockRow stock in _stocks)
        {
            if (GoodsTotalsIndex(stock.Good) < 0 && stock.Amount != Quantity.Zero) issues.Add($"stock of good {stock.Good} never produced");
        }
        return issues.ToImmutable();
    }

    public Quantity Produced(int good) => GoodsTotalsIndex(good) is var i and >= 0 ? _goods[i].Produced : Quantity.Zero;

    public Quantity Consumed(int good) => GoodsTotalsIndex(good) is var i and >= 0 ? _goods[i].Consumed : Quantity.Zero;

    /// <summary>Total stock of one good across all holders, computed from scratch.</summary>
    public Quantity TotalStock(int good)
    {
        Quantity sum = Quantity.Zero;
        foreach (StockRow stock in _stocks)
        {
            if (stock.Good == good) sum += stock.Amount;
        }
        return sum;
    }

    public void AddTo(ref StateHasher hasher)
    {
        hasher.Add(_minted);
        hasher.Add(_burned);
        hasher.Add(_accounts.Count);
        foreach (AccountRow row in _accounts)
        {
            hasher.Add((int)row.Account.Kind);
            hasher.Add(row.Account.Id);
            hasher.Add(row.Balance);
        }
        int nonZero = 0;
        foreach (StockRow stock in _stocks)
        {
            if (stock.Amount != Quantity.Zero) nonZero++;
        }
        hasher.Add(nonZero);
        foreach (StockRow stock in _stocks)
        {
            if (stock.Amount == Quantity.Zero) continue;
            hasher.Add((int)stock.Holder.Kind);
            hasher.Add(stock.Holder.Id);
            hasher.Add(stock.Good);
            hasher.Add(stock.Amount);
        }
        hasher.Add(_goods.Count);
        foreach (GoodTotals totals in _goods)
        {
            hasher.Add(totals.Good);
            hasher.Add(totals.Produced);
            hasher.Add(totals.Consumed);
        }
    }

    private int Find(AccountRef account)
    {
        int index = _accounts.BinarySearch(new AccountRow(account, Money.Zero));
        if (index < 0) throw new InvalidOperationException($"Unknown account {account}");
        return index;
    }

    private void AddStock(AccountRef holder, int good, Quantity delta)
    {
        var key = new StockRow(holder, good, Quantity.Zero);
        int index = _stocks.BinarySearch(key);
        if (index >= 0) _stocks[index] = _stocks[index] with { Amount = _stocks[index].Amount + delta };
        else _stocks.Insert(~index, key with { Amount = delta });
    }

    private int GoodsTotalsIndex(int good) => _goods.BinarySearch(new GoodTotals(good, Quantity.Zero, Quantity.Zero));

    private int GoodIndex(int good)
    {
        int index = GoodsTotalsIndex(good);
        if (index >= 0) return index;
        _goods.Insert(~index, new GoodTotals(good, Quantity.Zero, Quantity.Zero));
        return ~index;
    }

    private void Post(EntryKind kind, AccountRef from, AccountRef to, int good, Money money, Quantity quantity, int category) =>
        _entries.Add(new LedgerEntry(_tick, kind, from, to, good, money, quantity, category));

    private static void RequirePositive(Money amount)
    {
        if (amount <= Money.Zero) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive");
    }

    private static void RequirePositive(Quantity amount)
    {
        if (amount <= Quantity.Zero) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive");
    }

    private readonly record struct AccountRow(AccountRef Account, Money Balance) : IComparable<AccountRow>
    {
        public int CompareTo(AccountRow other) => Account.CompareTo(other.Account);
    }

    private readonly record struct StockRow(AccountRef Holder, int Good, Quantity Amount) : IComparable<StockRow>
    {
        public int CompareTo(StockRow other)
        {
            int byHolder = Holder.CompareTo(other.Holder);
            return byHolder != 0 ? byHolder : Good.CompareTo(other.Good);
        }
    }

    private readonly record struct GoodTotals(int Good, Quantity Produced, Quantity Consumed) : IComparable<GoodTotals>
    {
        public int CompareTo(GoodTotals other) => Good.CompareTo(other.Good);
    }
}

/// <summary>Read-only result of recomputing the ledger's identities. <see cref="Violations"/> is empty when money and goods are consistent.</summary>
public sealed record EconomyAudit(Money TotalMoney, Money Minted, Money Burned, ImmutableArray<string> Violations);
