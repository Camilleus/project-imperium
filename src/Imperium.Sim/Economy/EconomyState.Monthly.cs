using System;
using Imperium.Core.Numerics;

namespace Imperium.Sim.Economy;

internal sealed partial class EconomyState
{
    private const long MonthsPerYear = 12;

    /// <summary>
    /// Daily money circulation: dividends and public spending are paid out every day at one thirtieth of their monthly rate,
    /// so households never wait for a monthly pulse. The rates are per-month policy values.
    /// </summary>
    internal void RunCirculation(ReadOnlySpan<int> spendingPermille)
    {
        PayDividends();
        PaySpending(spendingPermille);
    }

    /// <summary>Monthly phase: demography. It moves people only, never money.</summary>
    internal void RunMonthly() => RunDemography();

    private void OwnersOf(CompanyRow company, out System.Collections.Generic.List<AccountRef> owners, out System.Collections.Generic.List<long> weights)
    {
        owners = new System.Collections.Generic.List<AccountRef>();
        weights = new System.Collections.Generic.List<long>();
        long held = 0;
        foreach (StakeRow stake in _stakes)
        {
            if (stake.CompanyId != company.Id) continue;
            owners.Add(stake.Owner);
            weights.Add(stake.SharePermille);
            held += stake.SharePermille;
        }
        if (held < 1000)
        {
            owners.Add(new AccountRef(AccountKind.Treasury, company.CountryId));
            weights.Add(1000 - held);
        }
    }

    /// <summary>Owners fund a company's wage bill in proportion to their shares, each only up to the money they hold. It is a transfer; nothing is created.</summary>
    private void Recapitalize(CompanyRow company, Money shortfall)
    {
        OwnersOf(company, out var owners, out var weights);
        var parts = new Money[owners.Count];
        Money.Split(shortfall, weights.ToArray(), parts);
        for (int i = 0; i < parts.Length; i++)
        {
            Money pay = parts[i] < _ledger.Balance(owners[i]) ? parts[i] : _ledger.Balance(owners[i]);
            if (pay > Money.Zero && owners[i] != company.Account) _ledger.Transfer(owners[i], company.Account, pay, TransferCategory.CapitalInjection);
        }
    }

    /// <summary>Each treasury pays its policy share to the country's cohorts in proportion to population.</summary>
    private void PaySpending(ReadOnlySpan<int> spendingPermille)
    {
        for (int country = 1; country < spendingPermille.Length; country++)
        {
            var treasury = new AccountRef(AccountKind.Treasury, country);
            Money amount = _ledger.Balance(treasury).MulRatio(spendingPermille[country], 1000L * Imperium.Core.Time.GameDate.DaysPerMonth);
            if (amount <= Money.Zero) continue;
            var recipients = new System.Collections.Generic.List<int>();
            var weights = new System.Collections.Generic.List<long>();
            for (int i = 0; i < _cohorts.Count; i++)
            {
                if (_cohorts[i].CountryId != country || _cohorts[i].Population <= 0) continue;
                recipients.Add(i);
                weights.Add(_cohorts[i].Population);
            }
            if (recipients.Count == 0) continue;
            var parts = new Money[recipients.Count];
            Money.Split(amount, weights.ToArray(), parts);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] > Money.Zero) _ledger.Transfer(treasury, _cohorts[recipients[i]].Account, parts[i], TransferCategory.PublicSpending);
            }
        }
    }

    /// <summary>
    /// A company pays out <c>PayoutPermille</c> per month (a thirtieth of it per day) of the cash above its wage reserve. The payout is split by ownership share with
    /// <see cref="Apportion"/>; whatever no private stake holds goes to the treasury of the company's country.
    /// </summary>
    private void PayDividends()
    {
        OwnershipRules rules = _rules.Ownership;
        for (int companyIndex = 0; companyIndex < _companies.Count; companyIndex++)
        {
            CompanyRow company = _companies[companyIndex];
            Money reserve = WageRate(company).MulRatio((long)company.TargetJobs * rules.ReserveDays, 1);
            Money excess = _ledger.Balance(company.Account) - reserve;
            if (excess <= Money.Zero) continue;
            Money payout = excess.MulRatio(rules.PayoutPermille, 1000L * Imperium.Core.Time.GameDate.DaysPerMonth);
            if (payout <= Money.Zero) continue;

            OwnersOf(company, out var owners, out var weights);
            var parts = new Money[owners.Count];
            Money.Split(payout, weights.ToArray(), parts);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] > Money.Zero && owners[i] != company.Account) _ledger.Transfer(company.Account, owners[i], parts[i], TransferCategory.Dividend);
            }
        }
    }

    /// <summary>
    /// Births and deaths per cohort as exact integer expectations. The fractional remainder is carried per cohort, so small cohorts still change
    /// and no random draw is needed.
    /// </summary>
    private void RunDemography()
    {
        DemographyRules rules = _rules.Demography;
        for (int i = 0; i < _cohorts.Count; i++)
        {
            CohortRow cohort = _cohorts[i];
            int satisfaction = cohort.NeedSatisfaction;
            long fertility = Math.Min(1000, (long)satisfaction * 1000 / rules.BirthSatisfactionThresholdPermille);
            long deathRate = rules.DeathPermillePerYear + (long)rules.StarvationDeathPermillePerYear * (1000 - satisfaction) / 1000;
            const long divisor = 1000L * 1000L * MonthsPerYear;

            long birthNumerator = checked(cohort.BirthCarry + cohort.Population * rules.BirthPermillePerYear * fertility);
            long births = birthNumerator / divisor;
            cohort.BirthCarry = birthNumerator % divisor;

            long deathNumerator = checked(cohort.DeathCarry + cohort.Population * deathRate * 1000);
            long deaths = Math.Min(cohort.Population, deathNumerator / divisor);
            cohort.DeathCarry = deathNumerator % divisor;

            cohort.Population = checked(cohort.Population + births - deaths);
            _cohorts[i] = cohort;
        }
    }
}
