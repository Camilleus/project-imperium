# Political Model

Status: Draft v1. Related: ECONOMY_MODEL §8, WORLD_MODEL §5, SIMULATION_DESIGN §4.

## 1. Design goals

- Government forms are **emergent combinations of parameters**, not selectable presets on a linear ladder.
- Society is composed of **dynamic interest groups** with real sources of power.
- Laws are **modular**, scoped, enforceable only to the extent of administrative capacity.
- Dynasties and influential families exist in every system.
- Revolutions and crises **emerge** from tensions, not from timers.
- Political history persists across regime change.
- All of it compiles to numbers the lower-layer systems read (ARCHITECTURE §3).

## 2. Conceptual stack

```
Institutions (rules + offices + organizations)     ← Government module
   ↑ shaped by / constrain
Groups (interests, power, demands)                 ← Society module
   ↑ aggregate
Cohorts (people, wealth, needs)                    ← Population (lower layer)

Law (rules compiled into policy parameters)        ← Law module
Administration (capacity to implement)             ← Administration + Regional Governance
People (rulers, officers, heads of families)       ← Dynasty module
```

## 3. Social interest groups

### 3.1 Representation
`SocialGroup { id, state(s)/scope, label key (derived), basis, members: sparse (cohortId → weight), wealth, size share, influence, organization, loyalty, satisfaction, aspirations, power sources, political objectives, alliances/rivalries (relations to other groups), leader(s) (Persons, optional), history }`.
- **Membership is derived, not assigned**: groups form around *bases* — occupation/class (landowners, peasants, merchants, workers, bureaucrats, officers, industrialists, intellectuals), religion (clergy, sect), culture/ethnicity/region (regional elites, minorities), ideology (reformists, traditionalists), or institutions (guilds, urban communities). A cohort can belong to several groups by weight (a Catholic peasant of the north).
- **Formation (T5)**: when a coherent set of cohorts shares a significant *grievance or interest* gap (satisfaction low on a shared axis, similar occupation/religion/region), exceeds minimal size and communication/organization conditions (literacy, urbanization, institutions, meeting ability) are met, a group is created with a label derived from its basis. **Split** when internal divergence of aspirations exceeds a threshold (e.g., reformist vs. radical wings). **Merge** when interests align and organizations coalesce. **Dissolution** when membership/influence drops below thresholds for sustained periods.
- Labels are *content-driven names for archetypes*; the underlying mechanics are generic.

### 3.2 Power and influence
**Sources of power** (each a measurable contribution): wealth share, population share, military control (officers/soldiers affiliation), organizational capacity (institutions, literacy, communication), legitimacy/ideological authority (clergy), control of strategic resources (food, trade routes, bureaucracy), and **institutional seats** (council seats, voting rights, offices, privileges).
`influence = Σ w_i × source_i` normalized within the state, modified by law (franchise, privileges) and by suppression/co-optation.

### 3.3 Satisfaction, loyalty and demands
- **Satisfaction** (per group, T2): weighted sum of living standards of members (ECONOMY §7), **policy match** (alignment between the group's preferences and active laws/policies), security, status/respect (privileges, representation), treatment of the group's culture/religion, and *relative* deprivation vs other groups.
- **Loyalty**: attachment to the regime/ruler/state, drifts toward satisfaction with inertia; boosted by legitimacy, patronage, shared identity, coercion (costly, fragile).
- **Aspirations & demands**: from the group's profile (data-defined archetype preferences + emergent grievances) the group generates **Demands** (e.g., lower land tax, representation, abolish guild privileges, stop debasement, religious toleration, autonomy for region X). Demands have urgency and escalating forms: petition → lobbying → strike/boycott → riot → armed uprising.
- **Alliances and rivalries**: pairwise relation scores shaped by shared/opposed interests and history; used for coalition dynamics (§7).

## 4. Government model (hybrid, emergent)

### 4.1 Parameters (no linear progression)
A state's government is a point in a multi-dimensional space:

| Dimension | Content | Examples |
|---|---|---|
| **Head of state** | Selection rule, term, powers, accountability, plurality (single, collegial, rotating) | Hereditary monarch, elected consul pair, war-chief by acclamation, appointed viceroy, rotating council, religious leader |
| **Legitimacy** | Sources & level (tradition, divine/ideological, performance, consent, force, law) | Dynastic tradition, sacred mandate, electoral consent, charismatic victory |
| **Centralization** | Where decisions & revenues sit | Highly centralized vs power with magnates/regions |
| **Federalism** | Formal division of competencies between center and constituent units | Unitary, confederal, federal |
| **Representation** | Who has voice and how (franchise, assemblies, estates, councils, parties) | Estates-general, senate of landowners, universal suffrage assembly |
| **Administration** | Capacity and form | Personal retinue, court & magnates, bureaucracy, professional civil service, specialized ministries |
| **Law** | Legal order, rule of law strength, codification, independence of courts | Customary, codified, constitutional |

Each dimension is further described by sub-parameters (continuous or categorical) stored in `GovernmentState`. **Labels** ("monarchy", "oligarchic republic", "theocracy", "federation", "military republic", "empire", "despotism"…) are *classified from the parameter vector* by data-defined rules for display, scenario text, diplomacy relations (e.g., "dynastic ties" conditions) and AI heuristics. A state can be a hybrid with multiple labels. New labels can be added by modders without code changes.

### 4.2 Institutions and offices
- **Institution** (data-defined): a rule-bundle + organizations + office slots (e.g., Royal Court, Senate, Council of Estates, Treasury Board, Governors, Courts, Church hierarchy, Guild assemblies, Standing Army). Each has: powers (which decisions require/allow it), composition (seats allocated by groups/families per rule), decision rule (consensus, majority, veto), cost, maintenance, and *transition rules* (how it can be created, reformed, abolished).
- **Offices** are filled by **Persons** (§8). Appointment rules vary: hereditary, election, appointment by head of state, lot, purchase, seniority.
- **Player influence**: *direct* (decisions the player's role legitimately controls: issue edicts, appoint, propose laws, command budget) and *indirect* (patronage, persuasion, funding groups, shaping institutions/succession, cultivating the dynasty, military backing). The player's power over a given decision is computed from the government parameters: an absolute monarch decides by edict; a republic requires winning council/assembly votes (simulated deterministically via group influence and relationship stakes, with the player able to lobby).
- **Player identity**: the player can play as ruler, dynasty head, ruling council figure or "guiding hand" archetype via scenario options; the *game does not require a person-as-avatar* — the player is an *entity with a mandate scope* defined by the active government (e.g., a "Regent of the Council" in a republic). This makes republics playable without ruler succession special-casing.

### 4.3 Legitimacy
`legitimacy[state][source]` in 0..1 each, weighted by culture/ideology; overall = weighted mix. Updated T2/T4 from events (victories/defeats, famine, succession quality, corruption, rule-of-law, fairness, religious alignment, consent signals). **Low legitimacy** lowers compliance and administrative effectiveness, raises rebellion odds, limits what the government can pass (laws that violate high-weight legitimacy sources cost heavily).

### 4.4 Government dynamics
Government parameters change through: **reforms** (player/institution actions with costs and group reactions), **crises** (see §9), **conquest/union** (merging institutions), **evolution** (slow drift: administrative growth, group-driven institutional creep like estates gaining a role in taxation), **collapse** (administrative failure → fragmentation to local rulers). No fixed path. Era packs define *available* institutions and reforms; the simulation decides which emerge.

## 5. Law

### 5.1 Structure
- `LawDef` (data): domain (constitutional, civil, criminal, economic, labor, agricultural/land, religious, administrative, fiscal, military, trade), parameters (typed knobs, e.g., `maxWorkingHours`, `landTenureType`, `inheritanceRule`, `tariffSchedule`, `heresyPenalty`), prerequisites (tech, institution, capacity), **effects** (policy parameters + modifiers + group preference alignment), **costs** (political capital, administration, enforcement), `scope` support.
- `LawInstance`: `{ def, scope (state / administrative division / region / city / group-specific / era-limited), parameter values, exceptions (by group, region, culture, estate), enacted tick, enacted by (institution/person), status (proposed, active, suspended, repealed), compliance record }`.
- Exceptions and privileges: e.g., "land tax 10% except for clergy and nobility in the north", "guild privilege in city X". Stored as scoped overrides evaluated in **policy compilation**.

### 5.2 Compilation to policy tables (key mechanism)
At change events and periodic checks, the Law module resolves all active laws into dense **PolicyTables** for the lower layers: e.g., `TaxRate[taxType][province][group]`, `MaxHours[province][skill]`, `TradeBarrier[link][good]`, `Franchise[group]`, `Allowed[enterpriseForm][province]`. Conflicts are resolved by explicit precedence (constitution > national > regional > local; specific > general; later > earlier unless entrenched). Compilation is deterministic, incremental (dirty scopes), and its output is hash-checked in tests.

### 5.3 Enactment, enforcement, compliance
- **Enactment**: via decision procedures defined by the government (edict, council vote, assembly vote with group coalitions, referendum, treaty). Enactment cost (political capital) and *support/opposition* from groups are computed pre-vote for UI.
- **Implementation is not guaranteed**: effective implementation `impl = f(administrative capacity in scope, resources allocated, local compliance/legitimacy, regional autonomy over the competency, corruption, group resistance)`. The policy table receives `de-facto value = lerp(prior de-facto, de-jure, impl)` per scope, converging over months/years. A law on paper with `impl = 0.2` has 20% of the effect; the UI shows *de jure* vs *de facto*.
- **Enforcement spending/capacity**: courts, police, inspectors, tax collectors, customs officers are administrative capacities (§6) and budget lines.
- **Unintended consequences** arise from consistent mechanics (evasion, informal economy, black markets for banned goods, group retaliation) rather than scripted effects.

### 5.4 Legal change and history
Repeal, amendment, suspension, emergency powers; entrenchment (requires supermajority/process). Law history stored (chronicle + per-law lifecycle) for "how did we get here" views and for group memory of broken promises (affects trust).

## 6. Administration and regional governance

### 6.1 Administrative capacity
- Capacity is a **resource pool per jurisdiction per function**: tax collection, justice, policing, public works, education administration, military recruitment, record-keeping/census, regulation. Components: personnel (officials by qualification), organization (offices, hierarchy, communication), institutions (bureaucratic forms), infrastructure (roads, writing/records tech), budgets, loyalty/corruption.
- **Forms** (hybrid, coexisting): personal rule (ruler's retinue; high loyalty, low scale), court & magnates (delegated control to nobles; self-financed, politically risky), bureaucracy (appointed salaried officials; scalable but costly), professional civil service (merit-based, low corruption, high cost), specialized ministries (functional depth), modern agencies. A state's administration is a **mix** with weights per function and per region.
- **Corruption** is a parameter per function/jurisdiction (diverts budget, lowers compliance); drivers: pay, oversight, norms, wealth distribution, legitimacy.

### 6.2 Regional governance (autonomy is a matrix, not a slider)
`AutonomyProfile` per administrative division: for each **competency** ∈ {taxation (which taxes), budget retention, education, courts (civil/criminal), police/security, infrastructure, language/culture policy, local law-making, military organization (levies, garrison), trade/customs, religion, appointments (governor selection)} a *holder* ∈ {center, region, shared, magnates, city} and an *intensity* (how much discretion). The profile is set by constitution/laws/treaties/privileges/historical charters and reflects power balance, not only player choice.
- **Governors/regional leaders**: Persons or institutions with loyalty, ambition, competence, and their own groups. Regional elites may form regional groups with demands (autonomy, tax share, language rights). Delegation mode (Delegated/Autonomous/Special) of cities and regions plugs in here: governors act under objectives or standing orders; failures/disloyalty emerge naturally.
- **Fiscal arrangements**: revenue assignment and **transfers** between levels (set by law) feed the budget model; conflicts arise from perceived unfairness.

## 7. Political process and coalitions

- **Decision procedures** are generic: a `DecisionRule` evaluates *support* of institutions/groups/persons with weights (votes, veto powers, patronage obligations). Result is deterministic given state and RNG for genuinely uncertain outcomes (close votes). Coalitions: groups align on proposals using preference vectors; the player/AI can *trade favors*, appoint, fund, bribe or threaten, each with consequences and costs (relationship, legitimacy, treasury).
- **Political capital** (a state-level scarce resource) represents the capacity to push reforms; accumulates from legitimacy, successes, ruler traits; spent on laws, edicts, appointments. Provides pacing for the player (no spamming reforms) and a hook for AI.

## 8. Dynasties and influential families

- **Persons** (individual entities, bounded set): `Person { id, name, birth/death, sex-as-biological-for-lineage, traits, abilities (admin, martial, diplomacy, intrigue, learning…), family/dynasty, parents, spouse(s), children, offices, loyalty/ambition, health, culture/religion, goals, relationships }`. Only *notable* persons are simulated (rulers, heirs, family heads, governors, generals, ministers, magnates, key merchants, clergy leaders, group leaders). Population remains cohorts; **a bounded roster** (target ≤ 20–40k alive at full scale) with LOD: minor persons exist as aggregated *family branches* until needed.
- **Dynasty / Family** (`Family` entity): members, holdings (estates, enterprises, offices, claims), prestige, wealth, marriage network, rivalries; can exist inside any government: *republican patrician families, merchant dynasties, clerical families, military clans, bureaucratic lineages*.
- **Succession** is institutional: a `SuccessionRule` per office/government: hereditary (primogeniture, ultimogeniture, agnatic/cognatic, partition, tanistry, seniority), elective (by electorate: electors/assembly/people), appointed (by predecessor/council/foreign suzerain), rotational, by lot, by combat/acclamation. Rules are data; **disputed successions** produce events/claimants/civil war risk based on legitimacy, strength of claimants, group backing.
- **Marriage and alliances** as diplomatic instruments (linked to Diplomacy module), **intrigue** (plots, assassination, blackmail) as optional later layer; designed as events/actions with success odds from abilities and relationships.
- **Aging and mortality** at T4 with finer resolution (monthly) for rulers; births from family composition. Deterministic seeded.
- **Traits** (data-driven) shape ability and behavior; trait inheritance probabilistic with seeded draws.

## 9. Crises, revolutions and political change (emergent)

- **Tension indices** per state/region (T2): `unrest = f(group satisfaction, loyalty, demand escalation, organization, repression capacity, legitimacy, recent shocks)`; computed per group and per region; plus **elite fracture** (rivalries within power-holding groups), **fiscal stress** (arrears, debt), **military loyalty**, **succession risk**, **external pressure**.
- **Crisis detection**: when a combination exceeds thresholds persistently, a **PoliticalCrisis** entity is created with type (famine riot, fiscal collapse, succession crisis, coup, regional secession, revolution, civil war, religious schism) and **actors** (groups, persons, regions) with objectives and strength. Crises have *phases* (build-up, confrontation, resolution) with player/AI options: concessions, repression, negotiation, reform, escape, foreign help.
- **Resolution mechanisms**: negotiated settlement (laws changed, power shared), suppression (success odds from military/administration; costs to legitimacy and groups), regime change (government parameters rewritten by winners' program), fragmentation (states split via StateTransition), foreign intervention.
- **Revolution** = *crisis with armed or mass mobilization whose winners rewrite institutions*. Not triggered by a flag but by group power shifts, unmet demands, elite defection and weak repression capability. The resulting government parameters derive from the victorious coalition's preferences — hence outcomes can be republics, military juntas, theocracies, reformed monarchies or collapse into warlordism.
- **Political memory**: grievances, former privileges, past betrayals, martyrs, claims, historic borders, and *precedents* (laws/regimes that existed) persist in group and state memory as modifiers and as content-event triggers (e.g., restoration movements).

## 10. External politics (interface only; full spec in a later document)

- **Diplomacy** (L6): relations (opinion components, trust, treaties, claims, alliances, dependencies), actions via commands; AI evaluates by interests derived from groups and state needs; treaty terms can contain law-like clauses (trade, borders, vassalage, shared institutions).
- **Warfare** (L6): abstracted strategic-level armies and logistics over provinces; war goals; war exhaustion linked to Society; mobilization from cohorts (manpower) and economy (supply). Detailed battle resolution is a *rule-based resolver*, not a tactical simulation.
- **Religion/culture**: affect legitimacy sources, group formation, law availability, diffusion and conflict (Religion module). Full design later; the political model reserves the hooks (legitimacy source, group basis, law domain).

## 11. Interfaces to other layers

| Published to lower layers (Policy views) | Read from lower layers (Stats views) |
|---|---|
| Tax rates/exemptions per scope | Income/wealth by group & region |
| Labor rules, franchise, enterprise-form permissions | Unemployment, wages, living standards |
| Trade policy parameters | Trade dependency, price indices (food, fuel) |
| Administrative capacity multipliers | Population/skill/literacy by region |
| Privileges, monopolies, procurement orders | Enterprise concentration, bankruptcies |
| Military manpower/obligation parameters | Demography (military age cohorts) |

## 12. MVP subset

| Area | MVP implementation |
|---|---|
| Groups | 5–6 groups derived from occupations (landowners, peasants, artisans, merchants, officials/clergy-lite); fixed *formation rules disabled* but data model supports dynamic form/split (formation system lands post-MVP; MVP groups are initial and can *change influence*, not be created—documented limitation) |
| Government | Parameter vector with ≥ 3 distinct archetypes in the world (hereditary monarchy, council/elective republic, tribal chiefdom) built from the same parameters; minimal institutions (Ruler, Council); legitimacy single scalar + 2 sources |
| Succession | Hereditary and elective rules, seeded; crises = disputed succession and tax revolt |
| Law | ~10 laws/policies: land tax rate, head tax, tariff, guild privilege on/off, enterprise subsidy, market regulation (price cap), granary policy, conscription, regional tax retention, trade embargo; scope: state + one regional override; de jure vs de facto implementation by administrative capacity |
| Administration | Single capacity scalar per function (tax, justice, public works) with corruption; two forms (personal/court vs bureaucracy) |
| Regional autonomy | 2–3 competencies (taxation retention, governor appointment, local law) per division |
| Dynasty | Rulers + heirs + a few noble/merchant families as persons; marriage minimal |
| Crises | Tax revolt, disputed succession, famine unrest → emergent, not scripted |
