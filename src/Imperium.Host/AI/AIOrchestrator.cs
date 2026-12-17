using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Api;

namespace Imperium.Host.AI;

/// <summary>What the policies decided so far and how it went.</summary>
public sealed record OrchestrationStats(long Passes, long Decisions, long Holds, long Submitted, long Accepted, long Rejected, long Faults, ImmutableDictionary<string, long> Rationales);

/// <summary>A policy that threw. The pass continues without it; the fault is kept and counted, never swallowed.</summary>
public sealed record AIFault(long Tick, ControllerId Controller, CountryId Country, string Policy, string Message);

/// <summary>An AI command the host refused. The command changed nothing.</summary>
public sealed record AIRejection(long Tick, ControllerId Controller, CountryId Country, string Policy, Reject Reason);

/// <summary>
/// Drives the AI of a host, one pass per tick before that tick's Input phase. It is the only code that asks policies to decide, for Player and Spectator sessions alike.
/// <list type="bullet">
/// <item>A country is eligible when an AI controller holds a Sovereign grant on it and no human controller does. Observers hold no grants and are never eligible; a human-ruled country is never evaluated.</item>
/// <item>Eligibility is recomputed every pass, each country is evaluated at most once per tick, in ascending country then controller order.</item>
/// <item>Every proposal goes through <see cref="ISimHost.Submit"/> like a human command: authorization, validation, request-ordered queue, command log. Rejections are recorded with country, policy and tick.</item>
/// <item>Nothing runs while time is paused (only <see cref="Advance"/> decides), and loading or replaying a save never reaches this class.</item>
/// </list>
/// </summary>
public sealed class AIOrchestrator
{
    private readonly SimHost _host;
    private readonly Func<ControllerId, CountryId, IAIDecisionPolicy>? _factory;
    private readonly int _fixedInterval;
    private readonly IComparer<(int Country, int Controller)> _order;
    private readonly Dictionary<(int Controller, int Country), (AIController Controller, IAIDecisionPolicy Policy)> _cache = new();
    private readonly Dictionary<long, (ControllerId Controller, CountryId Country, string Policy, long Tick)> _owned = new();
    private readonly List<AIFault> _faults = new();
    private readonly List<AIRejection> _rejections = new();
    private readonly Dictionary<string, long> _rationales = new(StringComparer.Ordinal);
    private AIConfiguration? _cachedFor;
    private long _passes;
    private long _decisions;
    private long _holds;
    private long _submitted;
    private long _accepted;
    private long _rejected;

    /// <summary>Follows the host's persisted <see cref="SimHost.AiConfiguration"/>, re-read every pass.</summary>
    public AIOrchestrator(SimHost host, IComparer<(int Country, int Controller)>? order = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        _order = order ?? DefaultOrder.Instance;
    }

    /// <summary>Custom policies, for tests and experiments; ignores the host configuration.</summary>
    public AIOrchestrator(SimHost host, Func<ControllerId, CountryId, IAIDecisionPolicy> policyFactory, int decisionIntervalTicks = 1)
        : this(host)
    {
        ArgumentNullException.ThrowIfNull(policyFactory);
        if (decisionIntervalTicks < 1) throw new ArgumentOutOfRangeException(nameof(decisionIntervalTicks));
        _factory = policyFactory;
        _fixedInterval = decisionIntervalTicks;
    }

    /// <summary>Every AI-governed country runs the default adaptive tax rule, whatever the host is configured with.</summary>
    public static AIOrchestrator WithAdaptiveTax(SimHost host, int decisionIntervalTicks = 1) =>
        new(host, (_, _) => new AdaptiveTaxPolicyAI(), decisionIntervalTicks);

    public IReadOnlyList<AIFault> Faults => _faults;

    public IReadOnlyList<AIRejection> Rejections => _rejections;

    /// <summary>Countries that would be evaluated now.</summary>
    public int ControllerCount => Eligible().Count;

    public OrchestrationStats Stats => new(_passes, _decisions, _holds, _submitted, _accepted, _rejected, _faults.Count, _rationales.ToImmutableDictionary(StringComparer.Ordinal));

    private string PolicyName => _factory is not null ? "custom" : _host.AiConfiguration.PolicyId;

    private List<(int Country, int Controller)> Eligible()
    {
        var humans = new HashSet<int>();
        var ai = new HashSet<int>();
        foreach (ControllerView c in _host.Server.Controllers)
        {
            if (c.Kind == ControllerKind.Human) humans.Add(c.Id.Value);
            else if (c.Kind == ControllerKind.Ai) ai.Add(c.Id.Value);
        }
        var ruledByHuman = new HashSet<int>();
        var candidates = new List<(int Country, int Controller)>();
        foreach (GrantView g in _host.Server.Grants)
        {
            if ((g.Permissions & Permission.Sovereign) == 0) continue;
            if (humans.Contains(g.Controller.Value)) ruledByHuman.Add(g.Country.Value);
            else if (ai.Contains(g.Controller.Value)) candidates.Add((g.Country.Value, g.Controller.Value));
        }
        candidates.RemoveAll(c => ruledByHuman.Contains(c.Country));
        candidates.Sort(_order);
        var seen = new HashSet<int>();
        candidates.RemoveAll(c => !seen.Add(c.Country));
        return candidates;
    }

    /// <summary>One pass at the host's current tick. Does not advance time.</summary>
    public void Decide()
    {
        AIConfiguration config = _host.AiConfiguration;
        int interval = _factory is not null ? _fixedInterval : config.DecisionIntervalTicks;
        if (_factory is null && config.IsOff) return;
        if (_host.Tick % interval != 0) return;
        if (!ReferenceEquals(_cachedFor, config))
        {
            _cache.Clear();
            _cachedFor = config;
        }
        _passes++;
        foreach ((int country, int controller) in Eligible())
        {
            var id = new ControllerId(controller);
            var target = new CountryId(country);
            if (!_cache.TryGetValue((controller, country), out (AIController Controller, IAIDecisionPolicy Policy) entry))
            {
                IAIDecisionPolicy policy = _factory is not null ? _factory(id, target) : config.CreatePolicy();
                entry = (new AIController(_host, id, target, policy), policy);
                _cache[(controller, country)] = entry;
            }
            AIDecision decision;
            try
            {
                decision = entry.Controller.Decide();
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                _faults.Add(new AIFault(_host.Tick, id, target, PolicyName, e.Message));
                continue;
            }
            _decisions++;
            _rationales[decision.Rationale] = _rationales.GetValueOrDefault(decision.Rationale) + 1;
            if (decision.ProposedCommand is not { } command)
            {
                _holds++;
                continue;
            }
            _owned[_host.Submit(command)] = (id, target, PolicyName, _host.Tick);
            _submitted++;
        }
    }

    /// <summary>
    /// Runs <paramref name="ticks"/> ticks: a decision pass, then one tick, repeatedly. Results of commands that were not this orchestrator's are returned.
    /// The outcome depends only on the number of ticks, never on how a caller splits them.
    /// </summary>
    public IReadOnlyList<CommandResult> Advance(int ticks)
    {
        if (ticks < 1) throw new ArgumentOutOfRangeException(nameof(ticks));
        var foreign = new List<CommandResult>();
        for (int i = 0; i < ticks; i++)
        {
            Decide();
            _host.Advance(1);
            foreach (CommandResult r in _host.DrainResults())
            {
                if (_owned.Remove(r.RequestId, out (ControllerId Controller, CountryId Country, string Policy, long Tick) who))
                {
                    if (r.Reason == Reject.None) _accepted++;
                    else
                    {
                        _rejected++;
                        _rejections.Add(new AIRejection(who.Tick, who.Controller, who.Country, who.Policy, r.Reason));
                    }
                }
                else foreign.Add(r);
            }
        }
        return foreign;
    }

    private sealed class DefaultOrder : IComparer<(int Country, int Controller)>
    {
        public static readonly DefaultOrder Instance = new();

        public int Compare((int Country, int Controller) x, (int Country, int Controller) y) =>
            x.Country != y.Country ? x.Country.CompareTo(y.Country) : x.Controller.CompareTo(y.Controller);
    }
}
