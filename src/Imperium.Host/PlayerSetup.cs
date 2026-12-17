using System;
using System.Collections.Generic;
using System.Linq;
using Imperium.Api;

namespace Imperium.Host;

/// <summary>Session setup that goes through the logged system-command path.</summary>
public static class PlayerSetup
{
    /// <summary>
    /// Makes <paramref name="human"/> the ruler of <paramref name="country"/> and hands the country it used to rule to the AI controller that held the chosen one,
    /// so no country is left without a governor. Applied on the next tick; all four grant changes are logged like any system command.
    /// </summary>
    public static void ChooseCountry(SimHost host, ControllerId human, CountryId country)
    {
        ArgumentNullException.ThrowIfNull(host);
        List<GrantView> grants = host.Server.Grants.ToList();
        GrantView? current = grants.FirstOrDefault(g => g.Controller == human);
        if (current is null) throw new ArgumentException("The human controller rules no country", nameof(human));
        if (current.Country == country) return;
        GrantView? displaced = grants.FirstOrDefault(g => g.Country == country) ?? throw new ArgumentException("No such country", nameof(country));
        host.SubmitSystem(new RevokeControl(human, current.Country));
        host.SubmitSystem(new RevokeControl(displaced.Controller, country));
        host.SubmitSystem(new GrantControl(human, country, Permission.Sovereign));
        host.SubmitSystem(new GrantControl(displaced.Controller, current.Country, Permission.Sovereign));
        host.Advance(1);
        if (host.DrainResults().Any(r => r.Reason != Reject.None)) throw new InvalidOperationException("The country assignment was refused");
    }
}
