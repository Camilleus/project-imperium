using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Imperium.Api;

namespace Imperium.Host.AI;

/// <summary>One decision pass over every AI-governed country: what the policies decided and what went wrong.</summary>
public sealed record OrchestrationStats(long Passes, long Decisions, long Holds, long Submitted, long Accepted, long Rejected, long Faults, ImmutableDictionary<string, long> Rationales);

/// <summary>A policy that threw. The pass continues without it; the fault is kept and counted, never swallowed.</summary>
public sealed record AIFault(long Tick, ControllerId Controller, CountryId Country, string Message);

/// <summary>
/// Drives the AI controllers of a host, one pass per tick, before that tick's Input phase. It is the only thing that asks policies to decide:
/// every proposal is submitted through <see cref="ISimHost.Submit"/> like a human command (so it is validated, logged and replayed), controllers are visited in
/// ascending id then country order, and a policy with nothing to do leaves the world running. Loading a save replays the logged commands and never calls a policy.
/// </summary>
public sealed class AIOrchestrator
{
    private readonly SimHost _host;
    private readonly List<AIController> _controllers = new();
    private readonly HashSet<long> _owned = new();
    private readonly List<AIFault> _faults = new();
    private readonly Dictionary<string, long> _rationales = new(StringComparer.Ordinal);
    private readonly int _interval;
    private long _passes;
    private long _decisions;
    private long _holds;
    private long _submitted;
    private long _accepted;
    private long _rejected;

    /// <param name="policyFactory">Builds the policy of one AI-governed country. Called once per country at construction.</param>
    /// <param name="decisionIntervalTicks">Policies are asked on ticks divisible by this; 1 asks every tick.</param>
    public AIOrchestrator(SimHost host, Func<ControllerId, CountryId, IAIDecisionPolicy> policyFactory, int decisionIntervalTicks = 1)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(policyFactory);
        if (decisionIntervalTicks < 1) throw new ArgumentOutOfRangeException(nameof(decisionIntervalTicks));
        _host = host;
        _interval = decisionIntervalTicks;
        var aiControllers = new HashSet<int>();
        foreach (ControllerView c in host.Server.Controllers)
        {
            if (c.Kind == ControllerKind.Ai) aiControllers.Add(c.Id.Value);
        }
        foreach (GrantView g in host.Server.Grants)
        {
            if (aiControllers.Contains(g.Controller.Value) && (g.Permissions & Permission.Sovereign) != 0)
                _controllers.Add(new AIController(host, g.Controller, g.Country, policyFactory(g.Controller, g.Country)));
        }
        _controllers.Sort((a, b) => a.Controller.Value != b.Controller.Value ? a.Controller.Value.CompareTo(b.Controller.Value) : a.Country.Value.CompareTo(b.Country.Value));
    }

    /// <summary>The default autonomy of M1: every AI-governed country runs the bounded adaptive tax policy.</summary>
    public static AIOrchestrator WithAdaptiveTax(SimHost host, int decisionIntervalTicks = 1) =>
        new(host, (_, _) => new AdaptiveTaxPolicyAI(), decisionIntervalTicks);

    public int ControllerCount => _controllers.Count;

    public IReadOnlyList<AIFault> Faults => _faults;

    public OrchestrationStats Stats => new(_passes, _decisions, _holds, _submitted, _accepted, _rejected, _faults.Count, _rationales.ToImmutableDictionary(StringComparer.Ordinal));

    /// <summary>One pass at the host's current tick: asks each policy and submits what it proposes. Does not advance time.</summary>
    public void Decide()
    {
        if (_host.Tick % _interval != 0) return;
        _passes++;
        foreach (AIController controller in _controllers)
        {
            AIDecision decision;
            try
            {
                decision = controller.Decide();
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                _faults.Add(new AIFault(_host.Tick, controller.Controller, controller.Country, e.Message));
                continue;
            }
            _decisions++;
            _rationales[decision.Rationale] = _rationales.GetValueOrDefault(decision.Rationale) + 1;
            if (decision.ProposedCommand is not { } command)
            {
                _holds++;
                continue;
            }
            _owned.Add(_host.Submit(command));
            _submitted++;
        }
    }

    /// <summary>
    /// Runs <paramref name="ticks"/> ticks: a decision pass, then one tick, repeatedly. Results of commands that were not this orchestrator's are returned so the caller can still report them.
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
                if (_owned.Remove(r.RequestId))
                {
                    if (r.Reason == Reject.None) _accepted++;
                    else _rejected++;
                }
                else foreign.Add(r);
            }
        }
        return foreign;
    }
}
