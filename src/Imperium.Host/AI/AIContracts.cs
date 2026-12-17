using System;
using Imperium.Api;

namespace Imperium.Host.AI;

/// <summary>Read-only information made from the controller's viewer-scoped snapshot.</summary>
public sealed record AIObservation(
    ControllerId Controller,
    CountryId Country,
    long Tick,
    ulong StateHash,
    WorldIdentityView Identity,
    CountryView OwnCountry,
    CountryEconomyView? OwnEconomy = null);

/// <summary>A policy result. A null command is an intentional no-op.</summary>
public sealed record AIDecision(ControllerId Controller, CountryId Country, ControllerCommand? ProposedCommand, string Rationale)
{
    public bool HasCommand => ProposedCommand is not null;
}

/// <summary>Pure decision logic. It receives bounded observation data and cannot mutate simulation state.</summary>
public interface IAIDecisionPolicy
{
    AIDecision Decide(AIObservation observation);
}

/// <summary>External controller adapter. Decisions are evaluated outside simulation execution and submitted normally.</summary>
public interface IAIController
{
    ControllerId Controller { get; }
    CountryId Country { get; }
    AIDecision Decide();
    long? SubmitDecision();
}

/// <summary>Minimal host-driven AI controller. It has no Simulation or ServerSnapshot reference.</summary>
public sealed class AIController : IAIController
{
    private readonly ISimHost _host;
    private readonly IAIDecisionPolicy _policy;

    public AIController(ISimHost host, ControllerId controller, CountryId country, IAIDecisionPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(policy);
        if (controller.Value <= 0) throw new ArgumentOutOfRangeException(nameof(controller));
        if (country.Value <= 0) throw new ArgumentOutOfRangeException(nameof(country));
        _host = host;
        Controller = controller;
        Country = country;
        _policy = policy;
    }

    public ControllerId Controller { get; }

    public CountryId Country { get; }

    public AIDecision Decide()
    {
        WorldSnapshot snapshot = _host.SnapshotFor(Controller);
        CountryView? ownCountry = null;
        foreach (CountryView country in snapshot.Countries)
        {
            if (country.Id == Country)
            {
                ownCountry = country;
                break;
            }
        }
        if (ownCountry is null) throw new InvalidOperationException("AI controller does not have a view of its assigned country");
        if (ownCountry.Control != ControlRelation.Self) throw new InvalidOperationException("AI controller does not hold a grant on its assigned country");

        CountryEconomyView? ownEconomy = null;
        if (snapshot.Economy is { } economy)
        {
            foreach (CountryEconomyView candidate in economy.Countries)
            {
                if (candidate.Country == Country)
                {
                    ownEconomy = candidate;
                    break;
                }
            }
        }

        AIObservation observation = new(Controller, Country, snapshot.Tick, snapshot.StateHash, snapshot.Identity, ownCountry, ownEconomy);
        AIDecision decision = _policy.Decide(observation) ?? throw new InvalidOperationException("AI policy returned null");
        if (decision.Controller != Controller || decision.Country != Country)
            throw new InvalidOperationException("AI policy returned a decision for a different controller or country");
        if (decision.ProposedCommand is { Issuer: var issuer } && issuer != Controller)
            throw new InvalidOperationException("AI policy proposed a command for a different controller");
        return decision;
    }

    public long? SubmitDecision()
    {
        AIDecision decision = Decide();
        return decision.ProposedCommand is { } command ? _host.Submit(command) : null;
    }
}

/// <summary>Deterministic first policy: hold a configured tax rate, changing it only when necessary.</summary>
public sealed class TaxPolicyAI : IAIDecisionPolicy
{
    private readonly int _targetBasisPoints;

    public TaxPolicyAI(int targetBasisPoints)
    {
        if (targetBasisPoints < 0 || targetBasisPoints > Limits.MaxTaxBasisPoints)
            throw new ArgumentOutOfRangeException(nameof(targetBasisPoints));
        _targetBasisPoints = targetBasisPoints;
    }

    public AIDecision Decide(AIObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (observation.OwnCountry.TaxBasisPoints == _targetBasisPoints)
            return new AIDecision(observation.Controller, observation.Country, null, "tax-rate-already-at-target");

        return new AIDecision(
            observation.Controller,
            observation.Country,
            new SetTaxRate(observation.Controller, observation.Country, _targetBasisPoints),
            "set-tax-rate-to-configured-target");
    }
}

/// <summary>
/// Deterministic economy-aware tax policy. Tax is withheld from wages, so a higher rate lowers household income and need satisfaction without guaranteeing more revenue.
/// Every <c>cooldownTicks</c> it looks at the own economy only: it cuts tax when needs are poorly met, raises it only while needs are healthy and the treasury is thin,
/// and otherwise holds. Steps are bounded and the rate stays inside [min, max]. The decision is a pure function of the observation.
/// </summary>
public sealed class AdaptiveTaxPolicyAI : IAIDecisionPolicy
{
    private readonly int _min;
    private readonly int _max;
    private readonly int _step;
    private readonly long _cooldownTicks;
    private readonly int _lowNeedsPermille;
    private readonly int _highNeedsPermille;
    private readonly int _reserveWageTicks;

    public AdaptiveTaxPolicyAI(int minBasisPoints = 500, int maxBasisPoints = 2000, int stepBasisPoints = 250, int cooldownTicks = 30,
        int lowNeedsPermille = 650, int highNeedsPermille = 800, int reserveWageTicks = 3)
    {
        if (minBasisPoints < 0 || maxBasisPoints > Limits.MaxTaxBasisPoints || minBasisPoints > maxBasisPoints) throw new ArgumentOutOfRangeException(nameof(maxBasisPoints));
        if (stepBasisPoints < 1 || cooldownTicks < 1 || reserveWageTicks < 1) throw new ArgumentOutOfRangeException(nameof(stepBasisPoints));
        if (lowNeedsPermille < 0 || lowNeedsPermille >= highNeedsPermille || highNeedsPermille > 1000) throw new ArgumentOutOfRangeException(nameof(lowNeedsPermille));
        _min = minBasisPoints;
        _max = maxBasisPoints;
        _step = stepBasisPoints;
        _cooldownTicks = cooldownTicks;
        _lowNeedsPermille = lowNeedsPermille;
        _highNeedsPermille = highNeedsPermille;
        _reserveWageTicks = reserveWageTicks;
    }

    public AIDecision Decide(AIObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (observation.OwnEconomy is not { } economy) return Hold(observation, "no-economy-view");
        if (observation.Tick % _cooldownTicks != 0) return Hold(observation, "cooldown");

        int current = observation.OwnCountry.TaxBasisPoints;
        int target = current;
        string rationale = "inside-hysteresis-band";
        if (economy.NeedSatisfactionPermille < _lowNeedsPermille)
        {
            target = Math.Max(_min, current - _step);
            rationale = "needs-poorly-met-lower-tax";
        }
        else if (economy.NeedSatisfactionPermille >= _highNeedsPermille && economy.TreasuryMilli < economy.LastTick.WagesMilli * _reserveWageTicks)
        {
            target = Math.Min(_max, current + _step);
            rationale = "needs-healthy-treasury-thin-raise-tax";
        }
        else if (current > _max)
        {
            target = _max;
            rationale = "above-ceiling-lower-tax";
        }
        else if (current < _min)
        {
            target = _min;
            rationale = "below-floor-raise-tax";
        }

        if (target == current) return Hold(observation, rationale);
        return new AIDecision(observation.Controller, observation.Country, new SetTaxRate(observation.Controller, observation.Country, target), rationale);
    }

    private static AIDecision Hold(AIObservation observation, string rationale) => new(observation.Controller, observation.Country, null, rationale);
}
