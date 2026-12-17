using System;
using System.Collections.Immutable;
using Imperium.Core.Numerics;
using Imperium.Core.Hashing;
using Imperium.Sim.World;

namespace Imperium.Sim.Economy;

/// <summary>One input consumed by a recipe batch.</summary>
public sealed record RecipeInput(int GoodId, Quantity Amount);

/// <summary>Ruleset-owned definition of a good. Keys are content identity; names remain presentation data.</summary>
public sealed record EconomicGood(int Id, string Key, Money BasePrice, int NeedTier, int DecayPermille);

/// <summary>Ruleset-owned population segment used by the economy. It is not a political or controller identity.</summary>
public sealed record CohortKindDefinition(string Key, int PopulationWeightPermille, Money InitialCashPerPerson, ImmutableArray<int> NeedGoods);

/// <summary>Ruleset-owned production recipe. A recipe with id zero is reserved for a natural deposit extractor.</summary>
public sealed record RecipeDefinition(
    int Id,
    string Key,
    ImmutableArray<RecipeInput> Inputs,
    int OutputGood,
    Quantity OutputAmount,
    Quantity LabourPerBatch,
    int DepositGood);

/// <summary>How firms hire and how much of a population can work. Hiring follows unsold stock: a firm with little stock hires, one with a glut fires.</summary>
public sealed record LabourRules(int WorkforcePermille, int LowCoverDays, int HighCoverDays, int JobStepPermille, int SalesSmoothingDays, int WageSharePermille = 700)
{
    public static LabourRules Default { get; } = new(600, 5, 20, 30, 16, 700);

    internal void Validate()
    {
        if (WorkforcePermille is < 1 or > 1000 || LowCoverDays < 0 || HighCoverDays <= LowCoverDays || JobStepPermille is < 1 or > 1000 || SalesSmoothingDays < 1 || WageSharePermille is < 1 or > 1000)
            throw new ArgumentException("Labour rules are invalid");
    }

    internal void AddTo(ref StateHasher hasher)
    {
        hasher.Add(WorkforcePermille);
        hasher.Add(LowCoverDays);
        hasher.Add(HighCoverDays);
        hasher.Add(JobStepPermille);
        hasher.Add(SalesSmoothingDays);
        hasher.Add(WageSharePermille);
    }
}

/// <summary>Monthly aggregate demography. Rates are per year in permille; satisfaction is 0..1000.</summary>
public sealed record DemographyRules(int BirthPermillePerYear, int DeathPermillePerYear, int StarvationDeathPermillePerYear, int SatisfactionSmoothingPermille, int BirthSatisfactionThresholdPermille)
{
    public static DemographyRules Default { get; } = new(45, 30, 80, 100, 600);

    internal void Validate()
    {
        if (BirthPermillePerYear is < 0 or > 1000 || DeathPermillePerYear is < 0 or > 1000 || StarvationDeathPermillePerYear is < 0 or > 1000
            || SatisfactionSmoothingPermille is < 1 or > 1000 || BirthSatisfactionThresholdPermille is < 1 or > 1000)
            throw new ArgumentException("Demography rules are invalid");
    }

    internal void AddTo(ref StateHasher hasher)
    {
        hasher.Add(BirthPermillePerYear);
        hasher.Add(DeathPermillePerYear);
        hasher.Add(StarvationDeathPermillePerYear);
        hasher.Add(SatisfactionSmoothingPermille);
        hasher.Add(BirthSatisfactionThresholdPermille);
    }
}

/// <summary>How equity in companies is first assigned. Ownership is a ledger-independent fact; social class never implies it.</summary>
public enum InitialOwnership
{
    /// <summary>No private stakes exist; all equity is held by the treasury of the company's country.</summary>
    StateHeld = 0,

    /// <summary>Each company is wholly held by the cohort of <see cref="OwnershipRules.OwnerCohortKind"/> in its settlement.</summary>
    CohortOfKind = 1,

    /// <summary>Each company is split by <see cref="OwnershipRules.Allocation"/>; what no rule assigns stays with the treasury of the company's country.</summary>
    Allocated = 2,
}

/// <summary>
/// One initial allocation rule: <see cref="SharePermille"/> of every company goes, split equally, to <see cref="Holders"/> cohort accounts of kind <see cref="CohortKind"/> in the company's country.
/// The holders are taken consecutively from the first <see cref="Pool"/> such cohorts (by id; 0 means all of them), starting at the company id modulo the pool size,
/// so a small pool concentrates ownership in few accounts and a large pool spreads it. No kind is special: any cohort kind may be named.
/// </summary>
public readonly record struct OwnerShareRule(int CohortKind, int SharePermille, int Holders, int Pool);

/// <summary>Ownership allocation and dividend policy. Dividends follow ownership shares only.</summary>
public sealed record OwnershipRules(InitialOwnership Initial, int OwnerCohortKind, int ReserveDays, int PayoutPermille)
{
    public static OwnershipRules Default { get; } = new(InitialOwnership.StateHeld, 0, 5, 1000);

    /// <summary>Used only with <see cref="InitialOwnership.Allocated"/>. The shares must not exceed 1000 in total; the rest is held by the treasury.</summary>
    public ImmutableArray<OwnerShareRule> Allocation { get; init; } = ImmutableArray<OwnerShareRule>.Empty;

    internal void Validate(int cohortKinds)
    {
        if (!Enum.IsDefined(Initial) || ReserveDays < 0 || PayoutPermille is < 0 or > 1000) throw new ArgumentException("Ownership rules are invalid");
        if (Initial == InitialOwnership.CohortOfKind && (OwnerCohortKind < 0 || OwnerCohortKind >= cohortKinds)) throw new ArgumentException("Ownership cohort kind is unknown");
        if (Initial != InitialOwnership.Allocated) return;
        if (Allocation.IsDefault) throw new ArgumentException("Ownership allocation must be initialized");
        int total = 0;
        foreach (OwnerShareRule rule in Allocation)
        {
            if (rule.CohortKind < 0 || rule.CohortKind >= cohortKinds || rule.SharePermille < 1 || rule.Holders < 1 || rule.Pool < 0 || rule.Pool != 0 && rule.Pool < rule.Holders)
                throw new ArgumentException("Ownership allocation rule is invalid");
            total = checked(total + rule.SharePermille);
        }
        if (total > 1000) throw new ArgumentException("Ownership allocation exceeds 1000 permille");
    }

    internal void AddTo(ref StateHasher hasher)
    {
        hasher.Add((int)Initial);
        hasher.Add(OwnerCohortKind);
        hasher.Add(ReserveDays);
        hasher.Add(PayoutPermille);
        if (Initial != InitialOwnership.Allocated) return;
        hasher.Add(Allocation.Length);
        foreach (OwnerShareRule rule in Allocation)
        {
            hasher.Add(rule.CohortKind);
            hasher.Add(rule.SharePermille);
            hasher.Add(rule.Holders);
            hasher.Add(rule.Pool);
        }
    }
}

/// <summary>
/// Simulation-affecting economy content and parameters. This is intentionally a concrete content table, not a plugin or scripting API.
/// </summary>
public sealed record EconomicRules(
    ImmutableArray<EconomicGood> Goods,
    ImmutableArray<CohortKindDefinition> CohortKinds,
    ImmutableArray<RecipeDefinition> Recipes,
    Money CompanyInitialCash,
    Money WagePerWorker, // minimum daily wage; actual wages follow the value a worker adds
    Quantity ConsumptionPerPerson,
    Quantity RawInitialStockPerRichness,
    Quantity RawCapacityPerRichness,
    int RawJobsPerRichness,
    int PriceStepPermille,
    int PriceChangeLimitPermille,
    int PriceFloorPermille,
    int PriceCeilingPermille)
{
    /// <summary>A good is in balance when stock covers this many days of demand; prices rise below it and fall above it.</summary>
    public int PriceTargetCoverDays { get; init; } = 10;

    /// <summary>Processing capacity of each recipe firm, as jobs per thousand people in its country.</summary>
    public int ProcessorJobsPermille { get; init; } = 90;

    public LabourRules Labour { get; init; } = LabourRules.Default;

    public DemographyRules Demography { get; init; } = DemographyRules.Default;

    public OwnershipRules Ownership { get; init; } = OwnershipRules.Default;

    public void Validate(WorldInfo world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (Goods.IsDefaultOrEmpty) throw new ArgumentException("Economy must define at least one good", nameof(Goods));
        if (Goods.Length > 30) throw new ArgumentException("Economy supports at most 30 goods", nameof(Goods));
        if (Goods.Length != world.Goods.Length) throw new ArgumentException("Economy goods must match the world goods table", nameof(Goods));
        for (int i = 0; i < Goods.Length; i++)
        {
            EconomicGood good = Goods[i];
            if (good.Id != i + 1 || good.Id != world.Goods[i].Id) throw new ArgumentException("Economy good ids must match the world table", nameof(Goods));
            if (string.IsNullOrEmpty(good.Key) || good.Key != world.Goods[i].Key) throw new ArgumentException("Economy good keys must match the world table", nameof(Goods));
            if (good.BasePrice <= Money.Zero) throw new ArgumentException("Economy base prices must be positive", nameof(Goods));
            if (good.NeedTier < 0 || good.DecayPermille < 0 || good.DecayPermille > 10_000) throw new ArgumentException("Economy good parameters are out of range", nameof(Goods));
            for (int j = 0; j < i; j++)
            {
                if (Goods[j].Key == good.Key) throw new ArgumentException("Economy good keys must be unique", nameof(Goods));
            }
        }

        if (CohortKinds.IsDefaultOrEmpty) throw new ArgumentException("Economy must define cohort kinds", nameof(CohortKinds));
        int weightTotal = 0;
        for (int i = 0; i < CohortKinds.Length; i++)
        {
            CohortKindDefinition kind = CohortKinds[i];
            if (string.IsNullOrEmpty(kind.Key) || kind.PopulationWeightPermille <= 0 || kind.InitialCashPerPerson < Money.Zero)
                throw new ArgumentException("Cohort kind parameters are invalid", nameof(CohortKinds));
            weightTotal = checked(weightTotal + kind.PopulationWeightPermille);
            for (int j = 0; j < i; j++)
            {
                if (CohortKinds[j].Key == kind.Key) throw new ArgumentException("Cohort kind keys must be unique", nameof(CohortKinds));
            }
            ValidateGoodList(kind.NeedGoods, world.Goods.Length, "cohort needs");
        }
        if (weightTotal != 1000) throw new ArgumentException("Cohort population weights must sum to 1000", nameof(CohortKinds));

        if (Recipes.IsDefault) throw new ArgumentException("Recipe table must be initialized", nameof(Recipes));
        for (int i = 0; i < Recipes.Length; i++)
        {
            RecipeDefinition recipe = Recipes[i];
            if (recipe.Id != i + 1 || string.IsNullOrEmpty(recipe.Key) || recipe.OutputGood < 1 || recipe.OutputGood > Goods.Length
                || recipe.OutputAmount <= Quantity.Zero || recipe.LabourPerBatch <= Quantity.Zero)
                throw new ArgumentException("Recipe parameters are invalid", nameof(Recipes));
            for (int j = 0; j < i; j++)
            {
                if (Recipes[j].Key == recipe.Key) throw new ArgumentException("Recipe keys must be unique", nameof(Recipes));
            }
            foreach (RecipeInput input in recipe.Inputs)
            {
                if (input.GoodId < 1 || input.GoodId > Goods.Length || input.Amount <= Quantity.Zero)
                    throw new ArgumentException("Recipe inputs are invalid", nameof(Recipes));
            }
            if (recipe.DepositGood < 0 || recipe.DepositGood > Goods.Length) throw new ArgumentException("Recipe deposit is invalid", nameof(Recipes));
            if (recipe.DepositGood != 0 && !world.Goods[recipe.DepositGood - 1].IsRaw) throw new ArgumentException("Recipe deposit must be a raw good", nameof(Recipes));
        }

        if (CompanyInitialCash < Money.Zero || WagePerWorker <= Money.Zero || ConsumptionPerPerson <= Quantity.Zero || RawInitialStockPerRichness <= Quantity.Zero || RawCapacityPerRichness <= Quantity.Zero || RawJobsPerRichness < 1)
            throw new ArgumentException("Economy seeding parameters are invalid", nameof(CompanyInitialCash));
        if (PriceStepPermille <= 0 || PriceChangeLimitPermille <= 0 || PriceFloorPermille <= 0 || PriceCeilingPermille < PriceFloorPermille)
            throw new ArgumentException("Economy price parameters are invalid", nameof(PriceStepPermille));
        if (PriceTargetCoverDays < 1) throw new ArgumentException("PriceTargetCoverDays must be positive", nameof(PriceTargetCoverDays));
        if (ProcessorJobsPermille < 0) throw new ArgumentException("ProcessorJobsPermille must not be negative", nameof(ProcessorJobsPermille));
        Labour.Validate();
        Demography.Validate();
        Ownership.Validate(CohortKinds.Length);
    }

    internal void AddTo(ref StateHasher hasher)
    {
        hasher.Add(Goods.Length);
        foreach (EconomicGood good in Goods)
        {
            hasher.Add(good.Id);
            AddText(ref hasher, good.Key);
            hasher.Add(good.BasePrice);
            hasher.Add(good.NeedTier);
            hasher.Add(good.DecayPermille);
        }
        hasher.Add(CohortKinds.Length);
        foreach (CohortKindDefinition kind in CohortKinds)
        {
            AddText(ref hasher, kind.Key);
            hasher.Add(kind.PopulationWeightPermille);
            hasher.Add(kind.InitialCashPerPerson);
            hasher.Add(kind.NeedGoods.Length);
            foreach (int good in kind.NeedGoods) hasher.Add(good);
        }
        hasher.Add(Recipes.Length);
        foreach (RecipeDefinition recipe in Recipes)
        {
            hasher.Add(recipe.Id);
            AddText(ref hasher, recipe.Key);
            hasher.Add(recipe.Inputs.Length);
            foreach (RecipeInput input in recipe.Inputs)
            {
                hasher.Add(input.GoodId);
                hasher.Add(input.Amount);
            }
            hasher.Add(recipe.OutputGood);
            hasher.Add(recipe.OutputAmount);
            hasher.Add(recipe.LabourPerBatch);
            hasher.Add(recipe.DepositGood);
        }
        hasher.Add(CompanyInitialCash);
        hasher.Add(WagePerWorker);
        hasher.Add(ConsumptionPerPerson);
        hasher.Add(RawInitialStockPerRichness);
        hasher.Add(RawCapacityPerRichness);
        hasher.Add(RawJobsPerRichness);
        hasher.Add(PriceStepPermille);
        hasher.Add(PriceChangeLimitPermille);
        hasher.Add(PriceFloorPermille);
        hasher.Add(PriceCeilingPermille);
        hasher.Add(PriceTargetCoverDays);
        hasher.Add(ProcessorJobsPermille);
        Labour.AddTo(ref hasher);
        Demography.AddTo(ref hasher);
        Ownership.AddTo(ref hasher);
    }

    private static void ValidateGoodList(ImmutableArray<int> goods, int count, string label)
    {
        if (goods.IsDefault) throw new ArgumentException(label + " must be initialized");
        foreach (int good in goods)
        {
            if (good < 1 || good > count) throw new ArgumentException(label + " contains an unknown good");
        }
    }

    private static void AddText(ref StateHasher hasher, string text)
    {
        hasher.Add(text.Length);
        foreach (char c in text) hasher.Add((int)c);
    }
}

/// <summary>The concrete historical MVP content used by the default ruleset.</summary>
public static class HistoricalRuleset
{
    public static EconomicRules Economy { get; } = Build();

    private static EconomicRules Build()
    {
        var goods = ImmutableArray.Create(
            new EconomicGood(Goods.Grain, "good.grain", Money.FromUnits(1), 0, 0),
            new EconomicGood(Goods.Fish, "good.fish", Money.FromUnits(1), 0, 0),
            new EconomicGood(Goods.Wood, "good.wood", Money.FromUnits(1), 1, 0),
            new EconomicGood(Goods.Stone, "good.stone", Money.FromUnits(1), 2, 0),
            new EconomicGood(Goods.Ore, "good.ore", Money.FromUnits(2), 1, 0),
            new EconomicGood(Goods.Wool, "good.wool", Money.FromUnits(2), 1, 0),
            new EconomicGood(Goods.Bread, "good.bread", Money.FromUnits(2), 0, 5),
            new EconomicGood(Goods.Cloth, "good.cloth", Money.FromUnits(3), 1, 2),
            new EconomicGood(Goods.Iron, "good.iron", Money.FromUnits(4), 1, 0),
            new EconomicGood(Goods.Tools, "good.tools", Money.FromUnits(6), 2, 0),
            new EconomicGood(Goods.Furniture, "good.furniture", Money.FromUnits(5), 2, 1),
            new EconomicGood(Goods.Wine, "good.wine", Money.FromUnits(4), 2, 2));
        var cohorts = ImmutableArray.Create(
            new CohortKindDefinition("cohort.laborer", 700, Money.FromUnits(2), ImmutableArray.Create(Goods.Grain, Goods.Bread, Goods.Fish)),
            new CohortKindDefinition("cohort.artisan", 200, Money.FromUnits(4), ImmutableArray.Create(Goods.Bread, Goods.Cloth, Goods.Furniture)),
            new CohortKindDefinition("cohort.elite", 100, Money.FromUnits(10), ImmutableArray.Create(Goods.Bread, Goods.Wine, Goods.Furniture)));
        var recipes = ImmutableArray.Create(
            new RecipeDefinition(1, "recipe.bread", ImmutableArray.Create(new RecipeInput(Goods.Grain, Quantity.FromUnits(1))), Goods.Bread, Quantity.FromUnits(1), Quantity.FromUnits(1), 0),
            new RecipeDefinition(2, "recipe.cloth", ImmutableArray.Create(new RecipeInput(Goods.Wool, Quantity.FromUnits(1))), Goods.Cloth, Quantity.FromUnits(1), Quantity.FromUnits(1), 0),
            new RecipeDefinition(3, "recipe.iron", ImmutableArray.Create(new RecipeInput(Goods.Ore, Quantity.FromUnits(1)), new RecipeInput(Goods.Wood, Quantity.FromUnits(1))), Goods.Iron, Quantity.FromUnits(1), Quantity.FromUnits(1), 0),
            new RecipeDefinition(4, "recipe.tools", ImmutableArray.Create(new RecipeInput(Goods.Iron, Quantity.FromUnits(1)), new RecipeInput(Goods.Wood, Quantity.FromUnits(1))), Goods.Tools, Quantity.FromUnits(1), Quantity.FromUnits(1), 0),
            new RecipeDefinition(5, "recipe.furniture", ImmutableArray.Create(new RecipeInput(Goods.Wood, Quantity.FromUnits(1)), new RecipeInput(Goods.Cloth, Quantity.FromUnits(1))), Goods.Furniture, Quantity.FromUnits(1), Quantity.FromUnits(1), 0),
            new RecipeDefinition(6, "recipe.wine", ImmutableArray.Create(new RecipeInput(Goods.Grain, Quantity.FromUnits(1))), Goods.Wine, Quantity.FromUnits(1), Quantity.FromUnits(1), 0));
        return new EconomicRules(goods, cohorts, recipes, Money.FromUnits(100), new Money(100), new Quantity(60), Quantity.FromUnits(20), Quantity.FromUnits(50), 40, 50, 100, 250, 4000);
    }
}
