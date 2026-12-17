using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;
using Imperium.Host.AI;

namespace Imperium.Host.Tests;

/// <summary>Independent acceptance checks for the M1.C economy at the host boundary (TEON-0156): viewer scoping with several grants, view purity, save fidelity and AI policy safety over many worlds.</summary>
public class EconomyAcceptanceHostTests
{
    private static readonly ControllerId P1 = new(1);
    private static readonly ControllerId P2 = new(2);

    private static SimHost NewHost(ulong seed, params ControllerId[] players) => new(new NewWorldOptions(seed, 4, players.ToImmutableArray()));

    private static string Flatten(CountryEconomyView c) =>
        $"{c.Country.Value},{c.Population},{c.Workforce},{c.Employed},{c.HouseholdCashMilli},{c.CompanyCashMilli},{c.TreasuryMilli},{c.NeedSatisfactionPermille},{c.Companies},{c.LastTick}"
        + string.Concat(c.Cohorts.Select(k => k.ToString())) + string.Concat(c.Goods.Select(g => g.ToString()));

    [Fact]
    public void AControllerWithTwoGrantsSeesExactlyThoseTwoCountriesAndTheyMatchTheServerView()
    {
        SimHost host = NewHost(21, P1, P2);
        host.SubmitSystem(new GrantControl(P1, new CountryId(3), Permission.Sovereign));
        host.Advance(45);

        EconomyView view = host.SnapshotFor(P1).Economy!;
        Assert.Equal(new[] { 1, 3 }, view.Countries.Select(c => c.Country.Value));
        foreach (CountryEconomyView seen in view.Countries)
        {
            CountryEconomyView server = host.Server.World.Economy!.Countries.Single(c => c.Country == seen.Country);
            Assert.Equal(Flatten(server), Flatten(seen));
        }
        Assert.Equal(new[] { 2 }, host.SnapshotFor(P2).Economy!.Countries.Select(c => c.Country.Value));
    }

    [Fact]
    public void RevokingAGrantRemovesTheCountryFromTheViewAtOnce()
    {
        SimHost host = NewHost(21, P1, P2);
        host.SubmitSystem(new GrantControl(P1, new CountryId(3), Permission.Sovereign));
        host.Advance(5);
        Assert.Equal(2, host.SnapshotFor(P1).Economy!.Countries.Length);
        host.SubmitSystem(new RevokeControl(P1, new CountryId(3)));
        host.Advance(1);
        Assert.Equal(new[] { 1 }, host.SnapshotFor(P1).Economy!.Countries.Select(c => c.Country.Value));
    }

    [Fact]
    public void BuildingAndReadingViewsEveryTickLeavesTheStateHashUntouched()
    {
        SimHost watched = NewHost(33, P1);
        SimHost unwatched = NewHost(33, P1);
        for (int i = 0; i < 90; i++)
        {
            watched.Advance(1);
            _ = watched.SnapshotFor(P1);
            _ = watched.SnapshotFor(P1).Economy;
        }
        unwatched.Advance(90);
        Assert.Equal(unwatched.Server.World.StateHash, watched.Server.World.StateHash);
    }

    [Fact]
    public void ViewWorkforceMatchesTheSumOfCohortWorkforcesWithinRounding()
    {
        SimHost host = NewHost(8, P1);
        host.Advance(200);
        CountryEconomyView view = host.SnapshotFor(P1).Economy!.Countries.Single();
        long perCohort = view.Cohorts.Sum(k => k.Population * 600 / 1000);
        Assert.InRange(view.Workforce - perCohort, 0, view.Cohorts.Length);
    }

    [Fact]
    public void ALoadedGameReproducesEveryViewFieldAndRejectedCommandsAreNotSaved()
    {
        SimHost live = NewHost(14, P1);
        long accepted = live.Submit(new SetTaxRate(P1, new CountryId(1), 2200));
        long rejected = live.Submit(new SetTaxRate(P1, new CountryId(1), Limits.MaxTaxBasisPoints + 1));
        long foreign = live.Submit(new SetPublicSpending(P1, new CountryId(2), 0));
        live.Advance(200);
        Assert.Contains(live.DrainResults(), r => r.RequestId == rejected && r.Reason != Reject.None);

        string save = SaveGame.Save(live);
        Assert.Contains("tax 1 1 2200", save);
        Assert.DoesNotContain($"{Limits.MaxTaxBasisPoints + 1}", save);
        Assert.DoesNotContain("spending 1 2", save);
        Assert.NotEqual(accepted, foreign);

        SimHost loaded = SaveGame.Load(save);
        Assert.Equal(string.Join("|", live.Server.World.Economy!.Countries.Select(Flatten)), string.Join("|", loaded.Server.World.Economy!.Countries.Select(Flatten)));
        live.Advance(60);
        loaded.Advance(60);
        Assert.Equal(live.Server.World.StateHash, loaded.Server.World.StateHash);
    }

    [Fact]
    public void LoadingReplaysEveryTickOfTheGameWhichIsTheCostASnapshotWouldRemove()
    {
        SimHost live = NewHost(2, P1);
        live.Advance(360);
        string save = SaveGame.Save(live);
        SimHost loaded = SaveGame.Load(save);
        Assert.Equal(live.Tick, loaded.Tick);
        Assert.Equal(360, loaded.Tick);
    }

    public static IEnumerable<object[]> Seeds() => Enumerable.Range(1, 8).Select(s => new object[] { (ulong)s });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void AdaptiveTaxPolicyIsBoundedSlowAndDeterministicOnManyWorlds(ulong seed)
    {
        (ulong hash, List<LoggedCommand> taxChanges) Run()
        {
            SimHost host = NewHost(seed);
            var ais = Enumerable.Range(1, 4).Select(c => new AIController(host, new ControllerId(c), new CountryId(c), new AdaptiveTaxPolicyAI())).ToArray();
            for (int day = 0; day < 360 * 6; day++)
            {
                foreach (AIController ai in ais) ai.SubmitDecision();
                host.Advance(1);
            }
            return (host.Server.World.StateHash, host.CommandLog.Where(e => e.Command is SetTaxRate).ToList());
        }

        (ulong hash, List<LoggedCommand> taxChanges) first = Run();
        (ulong hash, List<LoggedCommand> taxChanges) second = Run();
        Assert.Equal(first.hash, second.hash);

        var last = new Dictionary<int, (int tax, long tick)>();
        foreach (LoggedCommand entry in first.taxChanges)
        {
            var set = (SetTaxRate)entry.Command;
            int country = set.Country.Value;
            (int tax, long tick) previous = last.GetValueOrDefault(country, (1000, -30));
            Assert.InRange(set.BasisPoints, 500, 2000);
            Assert.True(Math.Abs(set.BasisPoints - previous.tax) <= 250);
            Assert.True(entry.Tick - previous.tick >= 30, "changes are at least one cooldown apart");
            last[country] = (set.BasisPoints, entry.Tick);
        }
    }

    [Fact]
    public void AdaptiveTaxPolicyNeverReversesDirectionEveryCooldownOnManyWorlds()
    {
        int worst = 0;
        for (ulong seed = 1; seed <= 6; seed++)
        {
            SimHost host = NewHost(seed);
            var ais = Enumerable.Range(1, 4).Select(c => new AIController(host, new ControllerId(c), new CountryId(c), new AdaptiveTaxPolicyAI())).ToArray();
            for (int day = 0; day < 360 * 8; day++)
            {
                foreach (AIController ai in ais) ai.SubmitDecision();
                host.Advance(1);
            }
            foreach (IGrouping<int, LoggedCommand> country in host.CommandLog.Where(e => e.Command is SetTaxRate).GroupBy(e => ((SetTaxRate)e.Command).Country.Value))
            {
                int previousTax = 1000;
                int previousSign = 0;
                int reversals = 0;
                foreach (LoggedCommand entry in country)
                {
                    int sign = Math.Sign(((SetTaxRate)entry.Command).BasisPoints - previousTax);
                    if (previousSign != 0 && sign != previousSign) reversals++;
                    previousSign = sign;
                    previousTax = ((SetTaxRate)entry.Command).BasisPoints;
                }
                worst = Math.Max(worst, reversals);
            }
        }
        Assert.True(worst <= 6, $"a country's tax reversed direction {worst} times in 8 years");
    }
}
