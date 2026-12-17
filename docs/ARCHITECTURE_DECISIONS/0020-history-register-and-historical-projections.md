# ADR-0020: History register and read-only historical projections

Status: accepted for the foundation slice (TEON-0159). Layers beyond territory are direction only.

## Context

The player must be able to browse the world's past: what happened, who held which province, and later how population and economy looked. The simulation has no wars, rulers, religion, culture or border changes yet; it has country policies, a ledger-backed economy and a command log with versioned replay saves (ADR-0009, ADR-0015). Nothing in the current state can reveal a past value: a live value says nothing about earlier ones.

## Decision

1. **Facts live in one append-only register, created by the simulation.** `Simulation` appends a `HistoryEvent` at the exact place it applies a change (never in the host, the client or an AI). It is neither the command log nor a post-hoc diff:
   - The command log holds *inputs*; many inputs are rejected or change nothing, and one input can cause several facts. Mirroring it would duplicate facts and let the two drift.
   - A post-hoc diff of snapshots cannot say why something changed and cannot see changes that cancel out.
   - A register written at the apply point has exactly one writer per fact and is rebuilt bit-identically by replay, so saves need no history section: loading replays the command log and the state-hash check covers the register.
2. **The register is part of authoritative state and of the state hash** (count, then every event field in order). A bug that emits a fact twice or in another order changes the hash, and cross-OS CI catches it.
3. **Event ids are dense, 1-based, allocated in publication order, never reused, never edited.** Ids are stable for as long as the world identity (ADR-0016 manifest hash) is the same; a different ruleset or build re-derives history by replay, so ids are never migrated. `Tick` is the tick whose Input or later phase produced the fact.
4. **Numeric event codes and field keys are persistent identity.** New fields are added to an event type only with a `SchemaVersion` bump; codes are never renumbered. `HistoryCatalog` lists every type with its category, visibility and whether any mechanic emits it; an unemitted type exists only so the vocabulary and projections are ready.
5. **One event, many chronicles.** A fact involving several countries is one event with a primary (actor) and secondary (affected) countries; country, province and ruler chronicles are indexed queries over the same events.
6. **Viewer scoping (ADR-0018).** Each type is `Public` or `Owner`. A viewer receives public events and the policy events of countries it governs. The browser never exposes controller ids.
7. **Past state is a read-only projection, never a rewind.** The active simulation is never restored, rolled back or branched. `TerritorialTimeline` rebuilds province holdings at any tick from genesis holdings plus territorial events, with periodic checkpoints (default every 1024 territorial events) so a lookup costs one checkpoint copy plus at most that many applications regardless of game length. The checkpoint cache is derived, never hashed, never saved.
8. **Time semantics.** The state "at tick T" is what a snapshot with `Tick == T` shows: it includes every event with `Tick < T`.
9. **Holdings are three facts, not one.** Formal owner, military controller and administrative integration are separate; occupation, liberation, transfer and integration are separate event types.
10. **Other layers** (population, economy, production, resources) will use periodic compact keyframes plus deterministic replay between them (ADR-0009 snapshot design, TEON-0040-A). A full per-tick snapshot is rejected; so is replay-from-zero per scrub (measured at about 0.35 s of simulation per game year with 8 countries, so a 500-year game would take minutes).

## Consequences

- Adding a mechanic that changes history means adding one `Record`/`Append` call at its apply point and flipping its catalog entry to `Emitted`; projections and UI need no change.
- Saves do not grow with history. Load time stays the replay time.
- Memory is about 180 bytes per event in the register; a million events is about 170 MiB, far above any realistic game.
- Anything that wants an LLM-written chronicle may read events; nothing may write them.
