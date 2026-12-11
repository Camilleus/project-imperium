# ADR-0012: Localization via keys and typed arguments; gettext .po in the client

- Status: Accepted
- Date: 2026-12-11

## Context
Polish and English at launch, more later. Polish has complex plural forms and grammatical cases. The simulation must not contain user-visible strings.

## Decision
- Sim, content and chronicle store `LocKey` + typed args (numbers, entity refs, dates). Chronicle entries are structured records rendered at display time.
- Client formats using Godot `TranslationServer` with `.po` files (CLDR plural rules; Polish has 3 plural categories).
- Entity names (procedurally generated) come from culture-specific name generators in data; declension for Polish proper names handled via optional case-forms in generator output or phrasing that avoids inflection (guideline for writers).
- Number/date/currency formatting in the client per locale; sim uses invariant formats only.
- CI check: missing/unused keys, placeholder mismatches between languages.

## Consequences
+ Runtime language switching, sim determinism unaffected, translation workflow standard.
− Grammar-heavy generated text needs careful phrase design; some content strings need per-case variants.
