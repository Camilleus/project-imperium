# Historical atlas (TEON-0159)

The atlas is the interactive face of the [history register](HISTORICAL_SYSTEM.md): a map that shows the world as it was at a chosen tick and a time axis that moves freely in both directions. It never changes the running game.

## 1. What is implemented in this slice

- A full-width **timeline bar** under the map ([TimelineBar.cs](../../client/Imperium.Client/TimelineBar.cs), logic in [HistoryTimeline.cs](../../client/Imperium.Client/Logic/HistoryTimeline.cs)): click or drag to scrub in either direction; mouse wheel and buttons to zoom and show the whole history; ±1 month, ±1 year, start, present; previous/next event; play backwards or forwards at five speeds (5 days/s to 2 years/s); pause; optional stop at events; year labels that adapt to the zoom; event markers drawn from bounded buckets so a million events cost a handful of marks.
- Clicking near a marker jumps to the nearest event (higher importance wins a tie), pauses playback, moves the map to that date and highlights the event's provinces.
- A **History tab** next to Economy and Province: world / my country / selected province scope, importance filter, category toggles, paged list, selected event details (recorded fields, secondary countries, cause), and the selected province's holdings history.
- The **political map at any past tick** reuses the existing map renderer: `MapCanvas.ShowHistory(PoliticalMapView?)` recolours provinces by their owner at that tick and outlines occupied provinces in the occupier's colour. There is no second map system and it uses the same province ids.
- While the past is shown the game clock is paused and the top bar says "Viewing the past". **Present** returns to the live map.

Range selection (from–to) and specific-tick entry exist in the logic (`SetRange`, `Seek`, `SeekYear`) but the UI has no input widget for them yet.

## 2. Time semantics

The tick shown is the tick of the snapshot the live game would have shown. A fact with `Tick = t` is visible from tick `t + 1`. "Jump to event" therefore lands on `t + 1`. Dates use the internal 12 × 30 calendar, year 1 at tick 0.

## 3. Map layers

Only layers with real data are offered. Today that is one.

| Layer | Source | Aggregation | Colouring | Legend | Historical resolution | When data is missing | Status |
|---|---|---|---|---|---|---|---|
| Political | register territorial events + genesis owners | none (per province) | owner colour; occupied provinces outlined in occupier colour | countries | exact at every tick | n/a | **implemented** |
| Population | cohorts per settlement | sum per province | sequential ramp | scale | monthly keyframes | "no data" hatch before the first keyframe | TEON-0051-W then TEON-0053-W |
| Economic | economy view per country | per country, painted by owner | sequential/diverging | scale | monthly keyframes | same | same |
| Production | company output per province | per province | categorical by good | goods | monthly keyframes | same | same |
| Resources | province deposits (immutable) | none | categorical | goods + richness | exact (static) | n/a | simple, needs the layer registry |
| Religious, Cultural | none: no such mechanic | — | — | — | — | layer not offered | blocked by mechanics |
| Military | none: no armies | — | — | — | — | not offered | blocked by mechanics |
| Diplomatic | none: no relations | — | — | — | — | not offered | blocked by mechanics |
| Administrative | none beyond owner | — | — | — | — | not offered | blocked by mechanics |

A religious or cultural map is never faked from country colour.

## 4. Layer composition (design, staged)

A layer stack with fixed slots keeps combinations readable:

1. **Base**: exactly one fill layer (political, or a thematic ramp).
2. **Thematic overlays**: at most one tint or hatch layer on top of a political base (for example Political + Population = political outlines with a population ramp fill). Two fills never overlap.
3. **Borders**: country borders always drawn; province borders by zoom.
4. **Labels**: collision-managed, dropped before borders at low zoom.
5. **Event markers**: the timeline's markers mirrored as map pins for the selected event.
6. **Legend and scale**: one block per active layer, listing its source and resolution.

Stage 1 (now): one base layer, the highlight and occupation outline. Stage 2: layer registry and one thematic layer at a time. Stage 3: base + one overlay. Combinations that would hide the political base are refused by the registry rather than left to the player.

## 5. Synchronisation rules

- Moving the cursor updates map and date; changing filters updates the markers and list.
- Selecting an event (list or marker) moves the cursor, stops playback and highlights its provinces.
- Selecting a province switches the History scope on request and lists every change of holder with the event that caused it.
- A game that advances keeps a cursor at the present following it; a cursor in the past stays put.

## 6. Scale

The register is indexed by country, province and ruler; a date range is a binary search. The timeline asks for at most about `width / 4` buckets, so cost is independent of event count (0.4 ms for five game years of events). The list shows 100 events per page.
