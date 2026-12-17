using System.Collections.Generic;
using Imperium.Api;

namespace Imperium.Client.Logic;

/// <summary>One monthly reading of a country's economy, taken from a snapshot. Presentation only; never part of the simulation.</summary>
public readonly record struct EconomySample(long Tick, long Population, int EmploymentPermille, int NeedsPermille, long TreasuryMilli, long PurchasesMilli = 0);

/// <summary>Keeps one sample per game month for the last two years so the player can see which way the economy is moving.</summary>
public sealed class EconomyHistory
{
    public const int Capacity = 24;
    public const int TicksPerMonth = 30;

    private readonly List<EconomySample> _samples = new();

    public IReadOnlyList<EconomySample> Samples => _samples;

    public void Clear() => _samples.Clear();

    /// <summary>Records the snapshot when it starts a new month; a tick that goes backwards (a loaded game) restarts the history.</summary>
    public void Observe(WorldSnapshot snapshot)
    {
        if (snapshot.Economy is not { Countries.Length: > 0 } economy) return;
        CountryEconomyView view = economy.Countries[0];
        if (_samples.Count > 0 && snapshot.Tick < _samples[^1].Tick) _samples.Clear();
        long month = snapshot.Tick / TicksPerMonth;
        if (_samples.Count > 0 && month <= _samples[^1].Tick / TicksPerMonth) return;
        CountryView country = snapshot.Countries[view.Country.Value - 1];
        int employment = view.Workforce <= 0 ? 0 : (int)(view.Employed * 1000 / view.Workforce);
        _samples.Add(new EconomySample(snapshot.Tick, view.Population, employment, view.NeedSatisfactionPermille, country.TreasuryMilli, view.LastTick.GovernmentPurchasesMilli));
        if (_samples.Count > Capacity) _samples.RemoveAt(0);
    }

    /// <summary>The sample taken <paramref name="monthsBack"/> months before the newest one, or null while the history is shorter.</summary>
    public EconomySample? Back(int monthsBack) => monthsBack < _samples.Count ? _samples[_samples.Count - 1 - monthsBack] : null;
}
