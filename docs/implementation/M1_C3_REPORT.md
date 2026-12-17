# M1.C3 — Production and work

Status: implemented on `feat/m1c-c3-production-work`, stacked on C2.

Each tick assigns available workers in ascending cohort/company order, bounded by job slots, workforce and company cash. Wages are Ledger `Transfer` postings. Extractors produce according to employed capacity; recipe companies compute batches from capacity, labor and every input inventory, post `Consume(InputUse)` for all inputs, and post `Produce` for the output. A batch is never posted when any limiting input is unavailable.

The system has no random correction or unordered iteration. `EconomyFlows` derives per-tick production, consumption and wages from the current Ledger journal for independent audit. Tests cover Ledger-backed flows, insufficient-input rejection, employment bounds, conservation, and repeated multi-seed hashes.
