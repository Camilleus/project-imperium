# Multi-World Target Architecture

Status: **proposal** (nothing here is implemented unless marked [IMPL]). Basis: [MULTI_WORLD_ARCHITECTURE_AUDIT](MULTI_WORLD_ARCHITECTURE_AUDIT.md) (`F-nn` references). Decisions that need owner approval are ADR proposals 0016–0018.

> **Universal infrastructure does not mean universal gameplay.** The platform supplies determinism, identity, commands, hosting, persistence, content loading and presentation plumbing. A *world* supplies the rules that make it that world. Where two worlds need different rules, they get different rules; they never get a lowest-common-denominator rule.

## 1. Vocabulary

| Term | Definition |
|---|---|
| **Platform** | Everything that is the same for every world: `Core`, the Sim kernel (scheduler, ledger, id/table machinery), `Api`, `Host`, `Headless`, persistence, content loader, the Godot client shell and rendering infrastructure. |
| **Ruleset** | The complete, immutable, versioned description of *how a world's simulation behaves*: content definitions (data), numeric parameters (data), the list of enabled systems (keys into a code registry), the world generator and its parameters, identity-dimension and population-kind declarations. This is what `Simulation.Create` consumes. |
| **Content pack** | A versioned, hash-identified bundle of definitions (and optionally localization/presentation resources). A ruleset is *composed of* packs (base → expansion → mod). |
| **World** | A product-level unit: one ruleset + its default packs + its scenarios + its presentation pack + its AI profiles + its localization. The Eons of Nations base game and future expansion settings are worlds in this architectural sense. |
| **Scenario** | A start condition inside a world (map or generator parameters, initial polities, rule options). Data. |
| **Presentation pack** | Client-side resources: visual profile, asset catalogue keyed by content key, UI theme, animation/audio banks. Never affects simulation state or hash. |
| **Era pack** | A *content* subset inside a ruleset (tech baseline, goods, buildings, needs). Existing doc term [DOC `WORLD_MODEL.md` §12]; it varies data, not mechanisms (F-15). |

## 2. Shared kernel vs. world: the central question

| | Universal (platform) | Configurable (ruleset data) | World-specific (code or art, owned by the world) |
|---|---|---|---|
| **Determinism** | fixed-point numerics, RNG derivation, state hashing, banned APIs, tick/phase order *machinery* | RNG stream registration by module key | — |
| **Identity & ids** | typed ids, tables, never-reused ids, key→dense-id interning | the keys themselves | — |
| **Commands** | command envelope, issuer, validation-twice, request ids, ordered application, command log, results | command *parameters* (limits, cooldowns) | the command types a world's modules add (typed, closed per ruleset) |
| **Hosting** | authoritative host, snapshot publication, join handshake, replay | which scenario/options | — |
| **World model** | entity tables, province graph, ownership | terrain/biome vocabulary, deposit tables, settlement kinds, map-generation parameters | generator *algorithm* if topology differs (crater+dome, Earth hex) |
| **Population** | cohort machinery, aggregation, transitions framework | population *kinds* (needs, lifecycle parameters), identity *dimensions* (ancestry, language, culture, religion…), occupations | species physiology models that are not parametrizable; non-biological "populations" |
| **Economy** | ledger, stock ledger, market clearing, recipes as data, taxes machinery | goods, recipes, buildings, needs, tax types, currencies | non-monetary mechanics that are not goods (e.g. binding of spirits) |
| **Politics** | laws-as-data + policy compilation, institutions-as-data, groups machinery | laws, institutions, succession rules, government parameters | exotic power structures that need new evaluation logic (e.g. a cult hierarchy with hidden offices) |
| **Technology/knowledge** | modifier tables, unlock graph machinery | tech trees, knowledge domains, costs | magic/rune systems as *modules* that publish modifiers |
| **Warfare** | combat resolution framework (when built) | unit types, doctrines | flying-ship or dragon combat rules |
| **Supernatural** | — | — | **entirely world-specific**: a module (code) + definitions (data). Not generalized (class C). |
| **AI** | controller interface = `Submit(Command)` | AI profile selection per ruleset | AI strategies that are world-specific |
| **Persistence** | container, section format, checksums, version policy | — | per-module section writers (each module owns its state) |
| **Presentation** | map renderer, camera rig, shader infrastructure, widget toolkit, snapshot binding | visual profile values | meshes, species models, architecture styles, UI theme, audio |
| **Localization** | key/arg machinery, `.po` pipeline | — | strings and name generators |

The test for placement: *can a designer produce this world difference by editing data alone?* If yes → ruleset data. *Does it require a new computation with its own state?* → world-specific module (code, tested, first-party). *Would two worlds need the same computation?* only then promote it to platform, and only after the second use exists (class C until then).

## 3. Layered picture

```
                         ┌────────────────────────────── Godot client ──────────────────────────────┐
                         │ shell (menu, map renderer, camera, widgets, snapshot binding)  [IMPL, 1 look] │
                         │   + PresentationPack(profile)  ◄── selected by WorldIdentity.PresentationKey   │
                         └───────────────▲───────────────────────────────────────┬───────────────────────┘
                                         │ snapshots (viewer-scoped, ADR-0018)    │ commands
                         ┌───────────────┴───────────────────────────────────────▼───────────────────────┐
                         │ Imperium.Api  — records only: Command, Snapshot, WorldIdentity, ISimHost  [IMPL no identity]
                         └───────────────▲───────────────────────────────────────┬───────────────────────┘
                                         │                                       │
        AI controllers ─ Submit() ───────┤        Imperium.Host (authoritative)  │  join handshake, log, replay, save/load
        (per-ruleset profile)            └───────────────┬───────────────────────┘
                                                         │ Create(Ruleset, Scenario, Players)
                         ┌───────────────────────────────▼────────────────────────────────────────────┐
                         │ Imperium.Sim                                                               │
                         │  kernel: scheduler, phases, ledger, modifier tables, command validation     │
                         │  ┌───────────────┐   enabled by ruleset.Systems (keys)                       │
                         │  │ system registry│──► [Tax][Economy][Population] …  [Magic]  [Spirits] …    │
                         │  └───────────────┘      shared modules              world-specific modules   │
                         └───────────────▲────────────────────────────────────────────────────────────┘
                                         │ immutable
                         ┌───────────────┴────────────────────────────────────────────────────────────┐
                         │ Ruleset = Packs (base → expansion → mod) + parameters + enabled system keys │
                         │ loaded & hashed by Content; M1: built from C# tables behind the same type   │
                         └───────────────▲────────────────────────────────────────────────────────────┘
                                         │
                         ┌───────────────┴────────────────────────────────────────────────────────────┐
                         │ Imperium.Core — numerics, RNG, ids/tables, events, hashing  [IMPL, world-agnostic]
                         └────────────────────────────────────────────────────────────────────────────┘
```

Assemblies stay as already planned (Core, Sim, Content, Persistence, Api, Host, Headless, Client). **No per-world assemblies and no plugin framework are proposed.** World-specific modules are namespaces in `Imperium.Sim` until a second, mechanism-heavy world exists; the architecture tests already enforce namespace boundaries, so a split along them is mechanical (ADR-0002).

## 4. The ruleset boundary (ADR-0017)

```csharp
// Imperium.Sim — shape only, not a spec
public sealed record Ruleset(
    RulesetId Id,                       // "imperium.history", "imperium.beyond_the_walls", ...
    RulesetVersion Version,
    ImmutableArray<PackRef> Packs,      // key, version, content hash — in load order
    ContentTables Content,              // goods, terrains, settlement kinds, population kinds, ...
    RuleParameters Parameters,          // tax cap, start date, initial rates, ...
    ImmutableArray<SystemKey> Systems,  // which registered systems run, and in what declared order
    string PresentationKey);            // hint to the client; not hashed into state
```

Rules for the boundary:

1. **Sim never names content.** No `Goods.Grain`; systems resolve `"good.grain"` once at ruleset load into a dense handle and use the handle. Dense ids are assigned from the ordered key table; the key table is what is saved (ADR-0005/0009).
2. **Rule numbers are parameters**, resolved into a typed `RuleParameters` struct at load. `Api` never repeats them as constants; clients read limits from the snapshot's ruleset section.
3. **Systems are registered in code by key** (`"system.tax"`, `"system.market"`, later `"system.magic"`). A ruleset lists the keys it enables; the scheduler orders them by the existing phase/layer declarations. A missing key in the registry is a load error. This is the *whole* extension mechanism: a static table, not reflection, not discovery, not scripting (consistent with ADR-0008).
4. **Display text is not Sim output.** Sim emits keys and typed arguments; names come from content/localization (ADR-0012). Procedurally generated proper names use a name-generator definition from the ruleset and are stored as part of state (hashed) *or* regenerated purely from ids (not hashed) — decided per world; either way the generator is data-selected.
5. **The M1 transition** costs one type: build the `Ruleset` from today's C# tables (`Goods.All`, terrains, kinds) and pass it in. The JSON pipeline stays deferred (ADR-0008 deferral is respected); only the seam moves forward.

### What is data and what is code

| Needs code (first-party, tested, deterministic) | Is data |
|---|---|
| a new *computation with its own state* (magic reserve dynamics, spirit-binding rules, species lifecycle that is not a parameter set) | goods, recipes, buildings, technologies and their modifiers, laws, institutions, succession rules, needs, occupations, population kinds, identity dimensions, terrain/biome vocabulary, deposit tables, settlement kinds, event definitions and their condition/effect trees, name generators, scenarios, AI profile *selection*, tax types and limits |
| a world generator whose *algorithm* differs (topology, layout) | generator parameters and tables |
| combat/diplomacy resolution rules unlike the shared ones | unit types, doctrines, costs |
| anything needing hidden state per viewer | which categories are visible to whom (visibility *rules* are code, *tags* are data) |

Community content is **data only** (ADR-0008; code mods remain post-1.0). This keeps multiplayer trust and determinism simple: only first-party code runs in the sim.

## 5. World identity and compatibility (ADR-0016)

```csharp
// Imperium.Api — plain records
public readonly record struct PackRef(string Key, string Version, ulong ContentHash);

public sealed record WorldIdentity(
    string RulesetKey, string RulesetVersion,
    ImmutableArray<PackRef> Packs,           // sim-affecting content
    ImmutableArray<string> Systems,          // enabled system keys
    string SimVersion,                       // build of the simulation rules
    int HashVersion, int RngVersion,         // ADR-0014 formats
    ulong OptionsHash,                       // scenario + options
    ulong ManifestHash);                     // hash of all of the above, in canonical order
```

`ManifestHash` is mixed into the **state hash seed** (so a content difference is a hash difference from tick 0), stored in the **command-log header**, the **save header**, every **snapshot** (so clients know what they are rendering) and the **join handshake**.

### Two-tier compatibility (enabled by ADR-0015: clients do not simulate)

| Party | Must match | Why |
|---|---|---|
| **Host ↔ replay / save / desync checker** | full `ManifestHash` (exact) | they execute rules; any difference changes outcomes |
| **Client ↔ host** | snapshot **contract version** and ability to **resolve every content key present in the snapshot** for display (names via loc, assets via catalogue) | clients only render and send commands; a client without an expansion's presentation pack can still join and see fallbacks (generic category asset, key-as-label) or be refused, by policy |

So "required content package" has two meanings: *simulation-required* (host only, hash-checked) and *presentation-required* (client, resolved by key with defined fallbacks). Expansion compatibility checks for multiplayer reduce to: the host's manifest is advertised; each client reports which packs it can present; the lobby shows missing presentation packs and the policy decides (refuse / fallback).

```
client                         host
  │── Hello(client build, contract ver, presentation packs[]) ─►│
  │◄─ Welcome(WorldIdentity, ManifestHash, your PlayerId) ──────│   refuse if contract ver unsupported
  │      policy: all keys presentable? else fallback|refuse     │
  │◄─ Snapshot(viewer = PlayerId) ──────────────────────────────│   scoped by visibility (ADR-0018)
  │── Command(issuer=PlayerId) ────────────────────────────────►│   validate, log, apply at Input phase
```

(Transport is out of scope; this is the contract the future networking assembly wraps around `ISimHost`.)

## 6. Save/load compatibility

**Minimum viable foundation (frozen with M1.G):**

- Header: container version; `WorldIdentity` (all fields above); seed; tick; hash/RNG versions (already required by ADR-0014); key tables per content kind (ADR-0009); **section list with per-section version and owning module key**.
- Loading: read header → compare `ManifestHash` and sim version with the running build → **exact match loads; any mismatch is refused with a precise diff** (which pack, which version). No silent best-effort load.
- Each module's section is keyed by module key, so enabling a new module in a later ruleset version yields "section absent" rather than corrupt reads.

**Deliberately not built now:** migrations between ruleset versions, partial loads, missing-pack stubs. **Requirements recorded for later (before the first expansion that changes existing data):**

| Event | Policy needed |
|---|---|
| Expansion *adds* content (new goods/techs) to an existing base save | save is expansion-incompatible unless a pack-add migration initialises new entities; default: new games only |
| Expansion *changes* base data/rules | ruleset version bump = new save lineage; migration function per (from,to) or refuse |
| Pack removed after save | refuse (sim-required) |
| Presentation pack missing | allowed, fallback visuals |
| Mod list differs | refuse; mods are part of the manifest |

## 7. Multiplayer, AI, determinism

- **One command interface for every actor.** Humans, scripted AI, world-specific AI (including any "possessed machine" intelligence a world may define) are controllers that call `Submit`. Controllers have a `ControllerId` and a *kind* (human/AI/none); the validator checks "issuer controls target", not "issuer is a human" (F-19, ADR-0018). World-specific AI therefore cannot bypass rules: it reads a viewer-scoped snapshot, issues typed commands.
- **Viewer-scoped snapshots.** `Snapshot(viewer)`; M1 returns the same content for all viewers (full information), but the signature and the host-side filtering point exist (F-20). Hidden information (secret offices, unexplored map, covert knowledge) later changes *what is filled in*, not the contract.
- **Determinism per world.** Every world-specific module follows the same banned-API rules (they live in the same assembly); RNG streams are derived from `(seed, moduleKey-derived id, tick, partition)`; system order is declared, not discovered. The manifest hash guarantees two hosts run the same rules.
- **Version validation** is the manifest check of §5 at join, replay start and load.

## 8. Presentation profiles

Goal: share technical infrastructure, allow different art. Proposed structure (build incrementally; today only the infrastructure half partly exists):

```
shared client infrastructure                      per-world PresentationPack (resources, selected by key)
─────────────────────────────                    ───────────────────────────────────────────────
snapshot binding, HostBridge, input               VisualProfile (.tres): palette, sun, sky, fog, post   [prototype exists, unmerged]
map renderer (data-texture/shader path)           AssetCatalog: content key → scene/mesh/sprite, with
camera rig (one continuous camera)                       fallback chain  key → category → generic
widget toolkit, tooltips, charts                  UiTheme: Godot Theme + layout variants
terrain/water shaders with *parameters*           AnimationLibrary: species/role → animation set
LOD, instancing, MultiMesh infrastructure         AudioBank, icon sets, label fonts
```

Rules: (1) the snapshot carries **content keys only** (`terrain`, `settlement kind`, `good`, later `species`, `building`), never colours or asset paths; (2) every `switch (key)` in client code is a defect to be replaced by a catalogue lookup the next time that code is touched (current offenders: `Palette.Terrain`, `MapCanvas` `s.Kind == "city"`, F-27); (3) shaders expose parameters, not world names; (4) `PresentationKey` in the ruleset selects the pack; the client may offer a user override (accessibility, art preference) since it cannot affect sim.

How the four looks map: **W1** baseline pack; **W2** same infrastructure, different `VisualProfile`, steam/rune architecture sets, spirit/machine models, fog/atmosphere post — the prototype's `beyond_the_walls_probe.tres` shows the profile layer works for mood; **W3** organic/mythological: largest asset-catalogue and culture-keyed architecture variance, therefore catalogue lookups must be by *culture/identity key* not just building type; **W4** expressive illustration: may need an alternative terrain material/shader set — allowed, since shaders are pack resources. Cost drivers are asset production and UI layout variants, not code.

What this does **not** claim: that a palette swap is enough for W3/W4 (F-28).

## 9. Original-IP safety (World Four)

An architectural, not a code, concern: content for W4 must not reuse distinctive elements of existing fictional universes. Proposed process-level controls, to be adopted when W4 content starts: a lore bible with provenance for names/phonologies; name generators authored from original phoneme sets; a content-lint step (CI) that checks display names and keys against a maintained denylist; human review gate in the content-pack release checklist. None of this belongs in Sim.

## 10. How the four worlds would be expressed (sanity check, no implementation)

| World | Mostly data | Needs world-specific modules (code) | Presentation pack |
|---|---|---|---|
| **1 The Eons of Nations historical base game** | everything in the current design; era packs | none beyond shared modules | baseline |
| **2 The Rise of Nexara** (formerly Beyond the Walls) | magical coal & runes as goods/techs/buildings with modifiers; reptilian/insectoid *species as population kinds* (needs, lifecycle parameters); cult institutions and laws; dome as terrain/feature; secret knowledge as visibility tags | Magic/rune module (if magic has dynamics beyond modifiers); *non-material beings inhabiting machines* (entity kind + controller kind "spirit"); vertical/air movement if flying ships need airspace; visibility rules | steam/rune architecture, machines, fauna, atmospheric profile |
| **3 Return of the Wild** | cultures/languages/religions as identity dimensions; assimilation/revival parameters; many culture-keyed packs | culture-emergence/transformation module if transitions exceed parametrized drift | culture-keyed architecture sets |
| **4 Mythological fantasy** (archived placeholder, not a canonical expansion) | species, kingdoms, cosmology as definitions; original name generators | mythic-force/curse modules only if they have own dynamics | expressive illustrative pack |
| **Planned expansion: Blood of Aporia** (not scheduled, not a numbered world above) | character-driven political simulation in the style of Crusader Kings: plots, assassinations, rivalries, dynasties, succession, secrets, influence networks | a character/relationship module with its own state and systems; hidden-information visibility (ADR-0018 viewer scope) | to be defined |

Constraint recorded for Blood of Aporia: a country (political identity), a controller (who issues commands) and an individual character are three distinct concepts; ADR-0018 keeps the first two apart, and no character framework is built before that expansion is scheduled.

If a cell in the middle column is empty for W1 and non-empty elsewhere, that is the design working: **shared modules do not get world-specific branches; worlds add modules.**

## 11. Things explicitly not proposed

A generic plugin framework; reflection/discovery of systems; scripting language for rules; open-ended property bags on entities; multi-assembly worlds; generalized topology; generalized "agent" abstraction; non-monetary ledger; migration infrastructure; a mod browser. Each is class C or B and has a named trigger in [MULTI_WORLD_ROADMAP](MULTI_WORLD_ROADMAP.md).
