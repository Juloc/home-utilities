# State (13 December 2026)

Work resumed on the owner's order ("Weiter volle kraft", then "alle apps"). Scope of v0.1.0: `docs/SCOPE.md` (decisions of 13 December).

## Where things stand (paused 13 December 17:10 until the limit resets)

- `dev`: logic port, base 2.0.0, data contract, plan (`docs/PLAN-v0.1.md`).
- `integrate` (not yet on dev, compiles; last quick check: all tests green except the prices page budget, fixed since; the newest bundle is unchecked):
  data and import (2a), prices (2c), photo logic (2d1), reminder (2e), the verified review fixes F1, F2, F4 (`docs/reviews/`).
- `pages` (pushed, builder 2b stopped before its report, checks never ran): year page and `/ablesen`; it declares a `[Budget]` for the
  store's own connections, which slice 2f removes (no exception may stay).
- Next: merge `pages` into `integrate`, one quick check, then 2f (data access through `c.Sql`/`c.Tx`), then F3 (import fixes I1-I10),
  then the full check with walkthrough and the merge into `dev`.

## Steps only the owner can do (put them in the release notes)

1. Home Assistant access for the export on this machine: `~/.config/ha-zaehler/config.json` and its token file (did not come along in the move).
2. AI app (live instance, first sign-in there first): connect home-utilities to the AI (scope ai), then on `/apps/<id>` of
   home-utilities tick "Files". Without it a photo answers 403 `ai_files_not_allowed`, shown as "Bilder sind für diese App in der KI-App nicht erlaubt".

## Before a release (none now; the owner bundles releases later)

- Base tags AI with images → slice 2d2 (photo page and the service that calls `HubAi` with images).
- Base's Confirm shows a fieldless problem and formats a date and number → `Pages/Prices/RemovePage.cs` goes back to `Confirm` (today it is composed from base parts: must not stay).
- Slice 2f (data access through `c.Sql`/`c.Tx`) and the import fixes I1-I10 (`docs/reviews/2026-12-13-FIXES.md`).
- The real import from Home Assistant once ha-zaehler's export exists, then pictures of every page to the owner.
