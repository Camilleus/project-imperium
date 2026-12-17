using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Core.Numerics;
using Imperium.Sim;
using Imperium.Sim.Economy;
using Imperium.Sim.World;

namespace Imperium.Experiments;

/// <summary>A named change to the economy ruleset. Variants compose with '+', applied left to right.</summary>
internal static class Variants
{
    private const int Laborer = 0;
    private const int Artisan = 1;
    private const int Elite = 2;

    internal static readonly string[] Catalogue =
    {
        "baseline",
        "own-A", "own-B", "own-C",
        "own-C-payout500", "own-C-payout250", "own-C-payout1000", "own-C-elite-needs", "own-C-reserve20", "reserve-0", "reserve-20", "payout-0", "payout-250", "payout-500",
        "raw-cap-x0.5", "raw-cap-x0.25", "raw-cap-x2", "raw-jobs-x0.5",
        "proc-jobs-x0.5", "proc-jobs-x2", "proc-jobs-x4",
        "cons-x0.5", "cons-x0.75", "cons-x1.5", "cons-x2",
        "wage-share-500", "wage-share-850", "wage-min-50", "wage-min-200", "workforce-450", "workforce-750",
        "tax-0", "tax-20", "tax-40", "spend-0", "spend-250", "spend-500",
        "gp-low", "gp-mid", "gp-high", "gp-mid-all", "gp-mid-sub", "gp-mid-wine",
        "guarantee-0", "guarantee-grain", "demand-all-goods", "price-cover-5", "price-cover-20", "labour-fast", "labour-slow",
    };

    internal static EconomicRules Apply(EconomicRules rules, string name)
    {
        switch (name)
        {
            case "baseline": return rules;
            case "own-A": return Own(rules, Alloc((Artisan, 100, 2, 0), (Elite, 100, 2, 0)));
            case "own-B": return Own(rules, Alloc((Laborer, 150, 3, 0), (Artisan, 150, 2, 0), (Elite, 200, 2, 0)));
            case "own-C": return Own(rules, Alloc((Elite, 700, 2, 2), (Artisan, 150, 1, 1)));
            case "reserve-0": return rules with { Ownership = rules.Ownership with { ReserveDays = 0 } };
            case "reserve-20": return rules with { Ownership = rules.Ownership with { ReserveDays = 20 } };
            case "payout-0": return Payout(rules, 0);
            case "payout-250": return Payout(rules, 250);
            case "payout-500": return Payout(rules, 500);
            case "own-C-payout500": return Payout(Apply(rules, "own-C"), 500);
            case "own-C-payout250": return Payout(Apply(rules, "own-C"), 250);
            case "own-C-payout1000": return Payout(Apply(rules, "own-C"), 1000);
            case "own-C-reserve20": return Apply(rules, "own-C") with { Ownership = Apply(rules, "own-C").Ownership with { ReserveDays = 20 } };
            case "own-C-elite-needs":
                return EliteNeeds(Apply(rules, "own-C"));
            case "raw-cap-x0.5": return rules with { RawCapacityPerRichness = rules.RawCapacityPerRichness.MulRatio(1, 2) };
            case "raw-cap-x0.25": return rules with { RawCapacityPerRichness = rules.RawCapacityPerRichness.MulRatio(1, 4) };
            case "raw-cap-x2": return rules with { RawCapacityPerRichness = rules.RawCapacityPerRichness.MulRatio(2, 1) };
            case "raw-jobs-x0.5": return rules with { RawJobsPerRichness = rules.RawJobsPerRichness / 2 };
            case "proc-jobs-x0.5": return rules with { ProcessorJobsPermille = rules.ProcessorJobsPermille / 2 };
            case "proc-jobs-x2": return rules with { ProcessorJobsPermille = rules.ProcessorJobsPermille * 2 };
            case "proc-jobs-x4": return rules with { ProcessorJobsPermille = rules.ProcessorJobsPermille * 4 };
            case "cons-x0.5": return rules with { ConsumptionPerPerson = rules.ConsumptionPerPerson.MulRatio(1, 2) };
            case "cons-x0.75": return rules with { ConsumptionPerPerson = rules.ConsumptionPerPerson.MulRatio(3, 4) };
            case "cons-x1.5": return rules with { ConsumptionPerPerson = rules.ConsumptionPerPerson.MulRatio(3, 2) };
            case "cons-x2": return rules with { ConsumptionPerPerson = rules.ConsumptionPerPerson.MulRatio(2, 1) };
            case "wage-share-500": return rules with { Labour = rules.Labour with { WageSharePermille = 500 } };
            case "wage-share-850": return rules with { Labour = rules.Labour with { WageSharePermille = 850 } };
            case "wage-min-50": return rules with { WagePerWorker = new Money(50) };
            case "wage-min-200": return rules with { WagePerWorker = new Money(200) };
            case "workforce-450": return rules with { Labour = rules.Labour with { WorkforcePermille = 450 } };
            case "workforce-750": return rules with { Labour = rules.Labour with { WorkforcePermille = 750 } };
            case "gp-low": case "gp-mid": case "gp-high": case "gp-mid-all": case "gp-mid-sub": case "gp-mid-wine": return rules;
            case "guarantee-0": case "guarantee-grain": return rules;
            case "tax-0": case "tax-20": case "tax-40": case "spend-0": case "spend-250": case "spend-500": return rules;
            case "demand-all-goods": return AllGoodsDemand(rules);
            case "price-cover-5": return rules with { PriceTargetCoverDays = 5 };
            case "price-cover-20": return rules with { PriceTargetCoverDays = 20 };
            case "labour-fast": return rules with { Labour = rules.Labour with { JobStepPermille = 100 } };
            case "labour-slow": return rules with { Labour = rules.Labour with { JobStepPermille = 10 } };
            default: throw new ArgumentException($"Unknown variant '{name}'. Known: {string.Join(", ", Catalogue)}");
        }
    }

    /// <summary>Policy variants change the initial country policy (a rule parameter), not the economy table.</summary>
    internal static RuleParameters ApplyPolicy(RuleParameters rules, string composite)
    {
        foreach (string part in composite.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            rules = part switch
            {
                "tax-0" => rules with { InitialTaxBasisPoints = 0 },
                "tax-20" => rules with { InitialTaxBasisPoints = 2000 },
                "tax-40" => rules with { InitialTaxBasisPoints = 4000 },
                "spend-0" => rules with { InitialSpendingPermille = 0 },
                "spend-250" => rules with { InitialSpendingPermille = 250 },
                "spend-500" => rules with { InitialSpendingPermille = 500 },
                "guarantee-0" => rules with { GuaranteedDeposits = System.Collections.Immutable.ImmutableArray<int>.Empty },
                "guarantee-grain" => rules with { GuaranteedDeposits = System.Collections.Immutable.ImmutableArray.Create(Imperium.Sim.World.Goods.Grain) },
                _ => rules,
            };
        }
        return rules;
    }

    /// <summary>Purchase policy variants are commands issued on the first tick, not ruleset changes. Returns null when the variant names none.</summary>
    internal static PurchasePolicy? PurchasePolicyOf(string composite, EconomicRules rules)
    {
        int staples = (1 << (Goods.Grain - 1)) | (1 << (Goods.Fish - 1)) | (1 << (Goods.Bread - 1));
        int all = Imperium.Sim.Economy.EconomyProcurement.Mask(rules);
        foreach (string part in composite.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part)
            {
                case "gp-low": return new PurchasePolicy(100, staples, null);
                case "gp-mid": return new PurchasePolicy(300, staples, null);
                case "gp-high": return new PurchasePolicy(800, staples, null);
                case "gp-mid-all": return new PurchasePolicy(300, all, null);
                case "gp-mid-sub": return new PurchasePolicy(300, staples, 700);
                case "gp-mid-wine": return new PurchasePolicy(300, 1 << (Goods.Wine - 1), null);
            }
        }
        return null;
    }

    internal static EconomicRules ApplyAll(EconomicRules rules, string composite)
    {
        foreach (string part in composite.Split('+', StringSplitOptions.RemoveEmptyEntries)) rules = Apply(rules, part);
        return rules;
    }

    private static ImmutableArray<OwnerShareRule> Alloc(params (int Kind, int Share, int Holders, int Pool)[] rules)
    {
        var builder = ImmutableArray.CreateBuilder<OwnerShareRule>(rules.Length);
        foreach (var r in rules) builder.Add(new OwnerShareRule(r.Kind, r.Share, r.Holders, r.Pool));
        return builder.MoveToImmutable();
    }

    private static EconomicRules Own(EconomicRules rules, ImmutableArray<OwnerShareRule> allocation) =>
        rules with { Ownership = rules.Ownership with { Initial = InitialOwnership.Allocated, Allocation = allocation } };

    private static EconomicRules Payout(EconomicRules rules, int permille) => rules with { Ownership = rules.Ownership with { PayoutPermille = permille } };

    private static EconomicRules EliteNeeds(EconomicRules rules)
    {
        ImmutableArray<CohortKindDefinition>.Builder kinds = rules.CohortKinds.ToBuilder();
        CohortKindDefinition elite = kinds[Elite];
        kinds[Elite] = elite with { NeedGoods = ImmutableArray.Create(Goods.Bread, Goods.Wine, Goods.Furniture, Goods.Cloth, Goods.Tools, Goods.Iron, Goods.Fish) };
        return rules with { CohortKinds = kinds.MoveToImmutable() };
    }

    private static EconomicRules AllGoodsDemand(EconomicRules rules)
    {
        ImmutableArray<CohortKindDefinition>.Builder kinds = rules.CohortKinds.ToBuilder();
        kinds[Artisan] = kinds[Artisan] with { NeedGoods = ImmutableArray.Create(Goods.Bread, Goods.Cloth, Goods.Furniture, Goods.Tools) };
        kinds[Elite] = kinds[Elite] with { NeedGoods = ImmutableArray.Create(Goods.Bread, Goods.Wine, Goods.Furniture, Goods.Tools) };
        return rules with { CohortKinds = kinds.MoveToImmutable() };
    }

    internal static IReadOnlyList<string> Names => Catalogue;
}

internal sealed record PurchasePolicy(int BudgetPermille, int GoodsMask, int? SpendingPermille);
