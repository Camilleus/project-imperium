# ADR-0015: Authoritative host with validated command log; multiplayer-ready, lockstep not pursued
- Status: Proposed (needs owner acceptance, D3). Supersedes the "multiplayer: no commitment / lock-step not a goal" notes in `GAME_DESIGN_DOCUMENT.md` and `SIMULATION_DESIGN.md`.
- Date: 2026-12-11

## Context
The product direction is multiplayer from the start (initially ~2–20 humans in one shared world, no hard cap), plus AI countries using the same interface. Existing ADRs already require commands as the only mutation path (ADR-0006), snapshot-based clients (ADR-0011) and bit-exact determinism (ADR-0004). Options: (a) **authoritative server** — one host runs the sim, clients send commands and receive snapshots/deltas; (b) **lockstep** — every client runs the full sim and exchanges commands per tick; (c) hybrid — authoritative server plus determinism used for replay, reconnect and desync detection.

## Decision
Adopt **(c)**: the host is authoritative; clients never simulate. Concretely:
- Every state change is a `Command` carrying an issuer `PlayerId`; the host validates (issuer controls target, ranges, cooldowns), assigns a request id, and applies at the Input phase of a tick. AI countries use the same `Submit` path.
- The host keeps an append-only command log keyed by tick. `seed + command log ⇒ same hash` is a tested invariant; this gives replay, reconnect (snapshot, or save + log tail) and desync/regression detection.
- Player count is data (collection of controllers), not a constant. Time control (pause/speed) is outside the sim contract and becomes a host/session policy when multiplayer exists.
- Networking is a separate future assembly that wraps `ISimHost`; `Imperium.Sim` stays free of I/O and threads. M1 ships only the in-process host.

## Consequences
+ Cheating-resistant (clients cannot alter state), tolerates client heterogeneity (a slow client cannot stall others, unlike lockstep), reconnect is natural.
+ Keeps determinism's benefits without requiring every client to match bit-for-bit at runtime.
− Server must be able to serve snapshots/deltas for ~20 clients: snapshot size and delta strategy are future work (M1 snapshots are small and full).
− Lockstep's bandwidth advantage is forgone; can be revisited as a transport optimisation because determinism is retained.

## Alternatives
Pure lockstep (rejected: one slow/disconnected player stalls the world, any desync is fatal, clients hold full state = information leak for hidden-info mechanics). Peer-to-peer (rejected: no authority, NAT, trust).
