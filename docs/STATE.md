# State (13 December 2026)

Work resumed on the owner's order ("Weiter volle kraft", then "alle apps"). Scope of v0.1.0: `docs/SCOPE.md` (decisions of 13 December).

## Done on dev

- Logic port with golden tests (74 green), base 2.0.0, data contract (migrations 001-004, `Service/IHomeStore.cs`).

## Running

- Builder 2a (branch `data`): HomeStore, import format (`docs/IMPORT-FORMAT.md`), `/import`.
- Builder 2b (branch `pages`): `/` year page and `/ablesen`.

## Next

- 2c settings page for prices and fees (after 2a's store), 2d2 photo with AI once base tags AI with images
  (`HubAi.AskAsync(..., IReadOnlyList<AiImage> images, ct)`; no stopgap, the owner's rule; FileDrop with Capture), 2e monthly reminder through base's `Notifier`.
- ha-zaehler builds `cli/zaehler.py export` to `docs/IMPORT-FORMAT.md`; the chief runs it once (file private, outside every repo).

## Steps only the owner can do (put them in the release notes)

1. Home Assistant access for the export on this machine: `~/.config/ha-zaehler/config.json` and its token file (did not come along in the move).
2. AI app (live instance, first sign-in there first): connect home-utilities to the AI (scope ai), then on `/apps/<id>` of
   home-utilities tick "Files". Without it a photo answers 403 `ai_files_not_allowed`, shown as "Bilder sind für diese App in der KI-App nicht erlaubt".

## Before a release (none now; the owner bundles releases later)

- Base tags AI with images → slice 2d2 (photo page and the service that calls `HubAi` with images).
- Base's Confirm shows a fieldless problem and formats a date and number → `Pages/Prices/RemovePage.cs` goes back to `Confirm` (today it is composed from base parts: must not stay).
- Slice 2f (data access through `c.Sql`/`c.Tx`) and the import fixes I1-I10 (`docs/reviews/2026-12-13-FIXES.md`).
- The real import from Home Assistant once ha-zaehler's export exists, then pictures of every page to the owner.
