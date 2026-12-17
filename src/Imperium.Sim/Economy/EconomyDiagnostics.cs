using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Core.Numerics;

namespace Imperium.Sim.Economy;

/// <summary>Money a cohort received or paid during the last tick, by purpose.</summary>
public readonly record struct CohortFlowDiagnostic(int CohortId, Money Wages, Money Dividends, Money PublicSpending, Money TaxPaid, Money Purchases, Money CapitalInjected);

/// <summary>Money a treasury received or paid during the last tick, by purpose.</summary>
public readonly record struct TreasuryFlowDiagnostic(int CountryId, Money Dividends, Money Tax, Money PublicSpending, Money CapitalInjected);

/// <summary>
/// What a company's next production step would face, computed from the current state without changing it:
/// the target headcount after adjustment, the head count its inputs allow (-1 for extractors), and the head count its cash plus owner funding can pay.
/// </summary>
public readonly record struct HiringDiagnostic(int CompanyId, int NextTarget, int InputLimit, int Affordable);

/// <summary>Read-only diagnostics for experiments. Derived from the ledger and state; never part of the state hash.</summary>
public sealed record EconomyDiagnostics(ImmutableArray<CohortFlowDiagnostic> Cohorts, ImmutableArray<TreasuryFlowDiagnostic> Treasuries, ImmutableArray<HiringDiagnostic> Hiring);

internal sealed partial class EconomyState
{
    internal EconomyDiagnostics Diagnostics()
    {
        var cohortIndex = new Dictionary<int, int>();
        for (int i = 0; i < _cohorts.Count; i++) cohortIndex[_cohorts[i].Id] = i;
        var wages = new Money[_cohorts.Count];
        var dividends = new Money[_cohorts.Count];
        var spending = new Money[_cohorts.Count];
        var tax = new Money[_cohorts.Count];
        var purchases = new Money[_cohorts.Count];
        var injected = new Money[_cohorts.Count];
        int countries = _markets.Count;
        var treasury = new Money[countries + 1, 4];
        foreach (LedgerEntry entry in _ledger.Entries)
        {
            if (entry.Kind != EntryKind.Transfer) continue;
            var category = (TransferCategory)entry.Category;
            if (entry.To.Kind == AccountKind.Cohort)
            {
                int i = cohortIndex[entry.To.Id];
                if (category == TransferCategory.Wage) wages[i] += entry.Money;
                else if (category == TransferCategory.Dividend) dividends[i] += entry.Money;
                else if (category == TransferCategory.PublicSpending) spending[i] += entry.Money;
            }
            if (entry.From.Kind == AccountKind.Cohort)
            {
                int i = cohortIndex[entry.From.Id];
                if (category == TransferCategory.Tax) tax[i] += entry.Money;
                else if (category == TransferCategory.Purchase) purchases[i] += entry.Money;
                else if (category == TransferCategory.CapitalInjection) injected[i] += entry.Money;
            }
            if (entry.To.Kind == AccountKind.Treasury)
            {
                if (category == TransferCategory.Dividend) treasury[entry.To.Id, 0] += entry.Money;
                else if (category == TransferCategory.Tax) treasury[entry.To.Id, 1] += entry.Money;
            }
            if (entry.From.Kind == AccountKind.Treasury)
            {
                if (category == TransferCategory.PublicSpending) treasury[entry.From.Id, 2] += entry.Money;
                else if (category == TransferCategory.CapitalInjection) treasury[entry.From.Id, 3] += entry.Money;
            }
        }
        var cohortRows = ImmutableArray.CreateBuilder<CohortFlowDiagnostic>(_cohorts.Count);
        for (int i = 0; i < _cohorts.Count; i++) cohortRows.Add(new CohortFlowDiagnostic(_cohorts[i].Id, wages[i], dividends[i], spending[i], tax[i], purchases[i], injected[i]));
        var treasuryRows = ImmutableArray.CreateBuilder<TreasuryFlowDiagnostic>(countries);
        for (int c = 1; c <= countries; c++) treasuryRows.Add(new TreasuryFlowDiagnostic(c, treasury[c, 0], treasury[c, 1], treasury[c, 2], treasury[c, 3]));

        var hiring = ImmutableArray.CreateBuilder<HiringDiagnostic>(_companies.Count);
        foreach (CompanyRow company in _companies)
        {
            int target = AdjustTarget(company, _rules.Labour);
            int inputLimit = -1;
            if (company.RecipeId != 0)
            {
                RecipeDefinition recipe = _rules.Recipes[company.RecipeId - 1];
                long batches = long.MaxValue;
                foreach (RecipeInput input in recipe.Inputs) batches = Math.Min(batches, _ledger.Stock(company.Account, input.GoodId).Milli / input.Amount.Milli);
                inputLimit = batches == long.MaxValue ? target : (int)Math.Min(int.MaxValue, (long)((Int128)batches * recipe.LabourPerBatch.Milli / Quantity.Scale));
            }
            int desired = Math.Min(UsefulJobs(company), inputLimit >= 0 ? Math.Min(target, inputLimit) : target);
            Money wageRate = WageRate(company);
            Money funds = _ledger.Balance(company.Account);
            Money shortfall = wageRate.MulRatio(desired, 1) - funds;
            if (shortfall > Money.Zero)
            {
                OwnersOf(company, out var owners, out var weights);
                var parts = new Money[owners.Count];
                Money.Split(shortfall, weights.ToArray(), parts);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (owners[i] == company.Account) continue;
                    Money balance = _ledger.Balance(owners[i]);
                    funds += parts[i] < balance ? parts[i] : balance;
                }
            }
            int affordable = wageRate <= Money.Zero ? int.MaxValue : (int)Math.Min(int.MaxValue, funds.Milli / wageRate.Milli);
            hiring.Add(new HiringDiagnostic(company.Id, target, inputLimit, affordable));
        }
        return new EconomyDiagnostics(cohortRows.MoveToImmutable(), treasuryRows.MoveToImmutable(), hiring.MoveToImmutable());
    }
}
