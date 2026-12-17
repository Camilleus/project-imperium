using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

/// <summary>The treasury balance is fully explained by the four reported flows: nothing enters or leaves it unseen.</summary>
public class TreasuryClosureTests
{
    private static readonly ControllerId P1 = new(1);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1500, 300)]
    [InlineData(4000, 1000)]
    public void TreasuryChangeEqualsReportedInflowsMinusOutflowsEveryDay(int tax, int spending)
    {
        var host = new SimHost(new NewWorldOptions(5, 4, ImmutableArray.Create(P1)));
        host.Submit(new SetTaxRate(P1, new CountryId(1), tax));
        host.Submit(new SetPublicSpending(P1, new CountryId(1), spending));
        host.Advance(1);
        long previous = host.SnapshotFor(P1).Countries[0].TreasuryMilli;
        for (int day = 0; day < 120; day++)
        {
            host.Advance(1);
            WorldSnapshot world = host.SnapshotFor(P1);
            CountryFlowView flow = world.Economy!.Countries.Single().LastTick;
            long expected = flow.TaxMilli + flow.TreasuryDividendsMilli - flow.PublicSpendingMilli - flow.TreasuryInjectionMilli;
            long now = world.Countries[0].TreasuryMilli;
            Assert.Equal(expected, now - previous);
            Assert.InRange(flow.TreasuryDividendsMilli, 0, flow.DividendsMilli);
            Assert.InRange(flow.TreasuryInjectionMilli, 0, flow.CapitalInjectionMilli);
            previous = now;
        }
    }
}
