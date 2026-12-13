# Plan for v0.1.0 (13 December 2026)

Scope: `docs/SCOPE.md` (the owner's decisions of 13 December). Base: 2.0.0 (2.0.1 brings AI with an image).
One slice per builder, one branch and one worktree each (`~/projects/home-utilities-wt/<branch>`), no two builders on the same files.
`HomeUtilitiesHost.cs` and the `Texts/*.txt` files are shared: each builder adds only its own lines and keys (prefix per slice); the chief merges.
Every build, test and check: `BASE_REPO=$HOME/projects/base nice -n 10 devq base/tools/check.sh [--quick]`.

| Slice | Branch | Owns | Starts | Done when |
| --- | --- | --- | --- | --- |
| 2a data and import | `data` | `Data/`, `Service/` (implements `IHomeStore`), `Pages/Import/`, keys `import.*`, `docs/IMPORT-FORMAT.md`, `docs/DECISIONS.md` | running | import twice = same database; check green |
| 2b year and reading pages | `pages` | `Pages/Year/`, `Pages/Read/`, `Pages/Home/HomePage.cs`, `Assets/app.css`, keys `year.*` `read.*`, walkthrough files | running | model = golden figures; walkthrough green |
| 2c prices and fees | `prices` | `Pages/Prices/`, `Logic/ConfigEdit.cs`, keys `prices.*` | after 2a's `HomeStore` is pushed | edits keep the config valid; check green |
| 2d1 photo logic | `photo` | `Logic/Exif.cs`, `Logic/MeterPhoto.cs`, `Service/IMeterReader.cs`, `Service/MeterReader.cs` | now | golden-style tests green |
| 2d2 photo page | `photo` (after merges) | `Pages/Read/Photo*.cs`, keys `photo.*` | after 2b is merged and base 2.0.1 is out | photo → AI → prefilled form, walkthrough green |
| 2e monthly reminder | `reminder` | `Workers/ReminderWorker.cs`, `Logic/ReminderRule.cs`, `Service/Reminder*.cs`, `Migrations/005_reminder.sql`, keys `reminder.*`, one card in `Pages/Home/SettingsPage.cs` | now | rule tests green; check green |

## 2c prices and fees

Page `/einstellungen/preise` (permission `base.settings`, a place under the settings foot, StepUp not needed: no secret).
Shows per meter the `prices.<meter>.unit` and `.day` lists (from, value) and per year `house.years.<year>.fee`.
Actions (post-redirect-get, one form each): add a price from a date (date not before the newest entry; value > 0, decimal with comma or point via `Checks.ParseValue`),
remove the newest price of a list (base confirmation), set the monthly fee of a year.
`Logic/ConfigEdit.cs` (pure, no I/O): `AddPrice(JsonNode doc, string meter, string list /* unit|day */, string from, decimal value)`,
`RemoveNewestPrice(doc, meter, list)`, `SetFee(doc, int year, decimal fee)`; each returns a NEW doc (deep clone) or an error code; then
`ConfigCheck.Validate(newDoc)` must be empty before `IHomeStore.SaveConfigAsync(newDoc, by)`. Without a config: a sentence and a link to `/import`.
Tests: ConfigEdit on the golden config (order kept, newest last, a date before the newest refused, remove on an empty list refused, the input doc unchanged); page refused without base.settings.

## 2d1 photo logic (no page)

- `Logic/Exif.cs`: port of `exifDate` (`www/calc.js` 42-72 in ha-zaehler) on `ReadOnlySpan<byte>`: the local date and time string `YYYY-MM-DDTHH:mm` or null.
  Tests: a made-up minimal JPEG with an Exif DateTimeOriginal (little and big endian), one with only DateTime 0x0132, one without Exif, one before 2001 (null), garbage (null).
- `Logic/MeterPhoto.cs`: the prompt (the German instructions of `readPhoto` in `www/reading-card.js` 125-150, word for word) and the JSON shape asked for
  (`stand`, `zaehlernummer`, `art`); `Parse(string answer)` reads the AI's text (JSON, also inside a ```json fence) into `MeterRead(decimal? Value, string Serial, string Kind)`,
  value through `Checks.ParseValue`; `Guess(serial, kind, readings)` as `guess` of the card (known serial first, then kind: warm → bad_warm, kalt → bad_kalt, waerme, strom).
  Tests: answers ok, fenced, empty fields, garbage; Guess cases.
- `Service/IMeterReader.cs`: `Task<Result<MeterRead>> ReadAsync(Guid person, byte[] jpeg, string mediaType, CancellationToken ct)`.
  `Service/MeterReader.cs`: until base 2.0.1 it answers the fixed code `ai_unsupported_input` (comment `STOPGAP until base 2.0.1: AI with an image`,
  the shape base will have: `AskAsync(person, purpose, system, text, images: IReadOnlyList<(string MediaType, byte[] Data)>, ct)`); the page then falls back to typing.
  Purpose key `readings.photo`. A refusal `ai_files_not_allowed` is shown as "Bilder sind für diese App in der KI-App nicht erlaubt".

## 2d2 photo page (later)

On `/ablesen`: "Zähler fotografieren" (FileDrop with Capture environment, accept image/*) and "Vorhandenes Foto wählen" (no capture; the date comes from Exif, not after now).
The browser scales the photo to about 2048 px (own small script, jpeg 0.85) before the upload; without script the server takes up to 12 MiB.
After the AI: the reading form of 2b prefilled (meter from Guess, value, serial, date), "aus dem Foto" next to the date; the person confirms with "Speichern" (the button is the confirmation).
The photo is not kept after the reading is saved (nothing to store, nothing to leak).

## 2e monthly reminder

`Workers/ReminderWorker.cs` (BackgroundService, CLAUDE.md map: timed jobs live in `Workers/`; like base's `BinPurgeWorker`, `TimeProvider`, a round every 15 minutes, `RunOnceAsync(now)` public for tests).
Rule (as the Home Assistant automation, without the washer, which needs the bridge): the second Saturday of the month (day 8 to 14), from 11:00 Europe/Berlin
until 16:00, once per month. `Migrations/005_reminder.sql`: `reminder_sent(month text primary key /* YYYY-MM */, sent_at timestamptz not null)`; insert first
(`on conflict do nothing`), send only when the insert took the month, so two servers or a restart never send twice.
Who: every active person whose roles give `readings.write` and who did not switch it off. Notification: `NotificationDraft("readings.monthly",
"Zähler ablesen", "Waschküche, Strom, Bad kalt, Bad warm und Heizung (kWh-Anzeige) fotografieren.", "/ablesen", "info") { Key = "readings.monthly" }`, sent after the commit.
Switch: one card on `/settings` "Monatliche Erinnerung ans Ablesen" (per person, base `SettingsStore`, default on).
Tests (pure rule in `Logic/ReminderRule.cs`): `Due(now)` true on second Saturdays 11:00-15:59 Berlin, false on the first and third Saturday, false at 10:59 and 16:00,
across DST; the month table blocks a second send; a switched-off person gets none.
