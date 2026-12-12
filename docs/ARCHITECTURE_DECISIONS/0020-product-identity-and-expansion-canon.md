# ADR-0020: The Eons of Nations product identity and expansion canon

- Status: Accepted
- Date: 2026-12-12

## Context

The repository uses **Project Imperium** as an internal codename and contains design documents using **Eons of Nexara**, **Beyond the Walls**, **Return of the Wild**, and **Blood of Aporia** with overlapping product and setting meanings. The product owner has established The Eons of Nations as the official base-game name and The Rise of Nexara as a future fantasy expansion/setting.

The existing Beyond the Walls material already describes the same crater/protected-world and fantasy-emergence concept: controlled knowledge, a dome or crater, magical coal, runes, species, dragons, spirits or machine intelligence, and flying ships. The audit found no separate gameplay or setting concept that justifies a second expansion identity.

## Decision

1. The official base game is **The Eons of Nations**.
2. **Project Imperium** remains an internal technical/project codename. Repository and code identifiers are unchanged.
3. **Eons of Nexara** is archived as a former base-game/franchise proposal. Historical references are preserved, but it is not used as the current base-game name.
4. **The Rise of Nexara** is the canonical name for the future fantasy expansion/setting.
5. **Beyond the Walls** is archived as the earlier working title/subtitle for The Rise of Nexara, not treated as a separate expansion.
6. **Return of the Wild** remains a distinct alternate-history and mythological expansion.
7. **Blood of Aporia** remains a distinct political and character-driven expansion, not a fantasy setting.
8. The Rise of Nexara's details remain proposals. No definitive species, map, chronology, lore, magic rules or technology rules are established by this decision.

## Architectural consequences

- The base simulation remains setting-agnostic.
- Rulesets and content define world-specific data; explicit tested first-party modules handle mechanisms that cannot be represented as data.
- Expansion identity belongs in product/content documentation and, when implemented, in the existing ruleset/world-identity mechanism.
- No generic plugin framework, speculative expansion interfaces, fantasy mechanics, character mechanics or gameplay systems are introduced by this ADR.

## Alternatives considered

- **A — Beyond the Walls as a subtitle or first chapter:** plausible, but the current documents use it as a broad world/expansion label; making The Rise of Nexara the canonical title is clearer.
- **B — Separate expansions:** rejected because the audited concepts overlap materially and no distinct second concept was found.
- **C — Archive Beyond the Walls as a working title and replace it with The Rise of Nexara:** accepted because it preserves the ideas while establishing one stable product identity.

## References

- [Product identity](../product/PRODUCT_IDENTITY.md)
- [Expansion catalogue](../product/EXPANSIONS.md)
- [Multi-world target architecture](../architecture/multi-world/MULTI_WORLD_ARCHITECTURE.md)
- [Expansion compatibility matrix](../architecture/multi-world/EXPANSION_COMPATIBILITY_MATRIX.md)
