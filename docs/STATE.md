# State (paused 2026-12-12)

Paused by the owner's decision of 2026-12-12 (side apps wait; JulOS, the main apps, To-Do and Calendar first). Nothing runs.

## Done

- Scope agreed with the owner (`docs/SCOPE.md`), architecture and build plan reviewed once by a second Opus (`docs/ARCHITECTURE.md`).
- Repository from base 2.0.0-dev.68, private on GitHub, branches `main` and `dev` (scaffold and docs only).
- Builder 1, step 1 (branch `logic`): template example removed, roles and placeholder page; quick check was green.
- Builder 1, step 2 (ha-zaehler branch `golden`): `cli/golden.mjs` and `test/golden.json`.

## Half done (branch `logic-wip`, not merged)

- Steps 3-5 of builder 1: all of `src/HomeUtilities/Logic/` and the golden tests. Last check red: 73 of 74 tests pass;
  `GoldenTests.Costs` fails only on the test side (start times compared as strings, "…Z" against "…00.000Z"): compare them as
  instants, run `base/tools/check.sh --quick` through devq, then merge `logic-wip` into `logic` and `logic` into `dev`.
- The query windows of the year card are copied into `Rows.cs` as comments and not yet checked in a run.
- The golden has seven `check` cases; the JS `check` has no serial parameter, serial is covered by `normSerial`.

## Builder 2b (branch `pages`)

Year page `/` and reading page `/ablesen` built against `IHomeStore` (docs/ARCHITECTURE.md section 6, "As built"); the walkthrough seed and pages list are in `scripts/`.

## Next after the pause

Opus review of builder 1, then builder 2a (data and import) and 2b (pages), section 8 of `docs/ARCHITECTURE.md`.
Waiting for base: bar chart and camera capture (next base batch), AI with an image and the Home Assistant link.
Finance: capability `utilities.payments` v1 is milestone 4; the shape goes to the finance chief once before it is built.
