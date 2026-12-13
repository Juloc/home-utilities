# Home Utilities: architecture and build plan for milestone 1

Plan of 2026-12-11, reviewed once by a second Opus. Scope: `docs/SCOPE.md`. File names such as `www/calc.js`, `cli/` and `test/`
refer to the repository `ha-zaehler` (the Home Assistant cards this app follows).

## 1. Principle

The calculation of the cards (`www/calc.js`) is the reference. The app ports it to C# function by function, with the same names
and the same results. The year page needs day and hour rows per statistic, as Home Assistant's recorder gives them to the
cards today; the app builds those rows itself from readings and from imported sensor hours. The year logic is ported unchanged;
only the source of the rows changes, and that source is checked against Home Assistant's own rows on real data (section 5).

## 2. Repository and base

- `base/scripts/new-app.sh home-utilities ~/projects/home-utilities --head --title "Home Utilities"`; check the base
  version live first (C-17; at planning time base `dev` is 2.0.0-dev.68, no v2 tag exists, so `--head`). Namespace `HomeUtilities`.
- Private GitHub repository `Juloc/home-utilities`, branches `main` and `dev`; builders work on their own branch and worktree.
- Remove the example feature of the template (base `docs/GUIDE.md` 9-30).
- UI texts German, code and docs English.
- `docs/DECISIONS.md` gets (DATA-03): "Readings, settings and sensor hours belong to the household, not to one person:
  everyone with `readings.read` sees them, only `base.settings` changes settings, because one home has one set of meters."

## 3. Data (PostgreSQL, plain SQL through Base.Data, migrations `src/HomeUtilities/Migrations/NNN_name.sql`)

```
001_readings.sql
  reading(id uuid primary key,
          meter_id text not null check (meter_id in ('bad_kalt','bad_warm','keller','waerme','strom')),
          taken_at timestamptz not null, value numeric(18,6) not null,
          new_meter boolean not null default false, serial text null,
          source text not null check (source in ('hand','photo','import')),
          created_by uuid null, created_at timestamptz not null default now(),
          unique (meter_id, taken_at))
  reading_deleted(meter_id text not null, taken_at timestamptz not null, deleted_at timestamptz not null,
                  deleted_by uuid null, primary key (meter_id, taken_at))   -- an import never brings these back
002_settings.sql
  home_config(id int primary key check (id = 1), doc jsonb not null, updated_at timestamptz not null, updated_by uuid null)
  home_config_history(id bigserial primary key, doc jsonb not null, saved_at timestamptz not null, saved_by uuid null)
003_sensors.sql
  sensor_hour(statistic_id text not null, start timestamptz not null, change numeric(18,6) not null,
              primary key (statistic_id, start))
004_import.sql
  import_pending(id uuid primary key, created_by uuid not null, created_at timestamptz not null, payload jsonb not null)
```

- Names and units of the meters come only from `Meters.cs` (no meter table that could drift).
- `home_config.doc` keeps exactly the shape of `zaehler_config` (ha-zaehler `docs/DATA.md`); every write copies the old doc
  into `home_config_history` first.
- `sensor_hour` holds the hourly `change` of every Home Assistant statistic the config names (`power.import`, `export`,
  `importCost`, `exportCredit`, `rawImport`, `rawExport`, `solar`, `devices[].use/.cost`).
- Reading writes: one row per reading, insert or delete by id, never rewrite the set (ha-zaehler lesson "a reading was lost").
  Deleting writes `reading_deleted`.

## 4. Logic (`src/HomeUtilities/Logic/`, pure static C#, no I/O, `decimal`)

| C# file | ports from `www/calc.js` |
| --- | --- |
| `JsTime.cs` (new) | the time and number rules of the JS, in one place (see below) |
| `Meters.cs` | `METERS`, `meterSet` |
| `Series.cs` | `round`, `series`, `costs`, `without`, `measured`, `intervals`, `expected`, `takeover`, `statistics` (usage and cost points only) |
| `Checks.cs` | `parseValue`, `normSerial`, `check` (with a `now` parameter) |
| `Year.cs` | `categories`, `yearFigures`, `yearUse`, `averages`, `months`, `latestFor` |
| `Money.cs` | `paidFor`, `forecast`, `preview`, `powerCost`, `payback`, `payments` |
| `ConfigCheck.cs` | `validate` |
| `Rows.cs` (new) | the rows the card gets from the recorder, see below |

`exifDate` is not ported in milestone 1.

**`JsTime` rules.** A date-only string (`"2024-01-01"`, price dates, `sensorSince` if date-only, `fixed[i][0]`) is UTC midnight,
as `Date.parse` does. `solar.since + "T00:00:00"`, `new Date(y, m, d)` and `setHours(12)` are local `Europe/Berlin` time
(use `TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")`, never the machine zone; containers run in UTC). Never call
`DateTimeOffset.Parse` without an explicit offset rule. Rounding as JS `Math.round` (half toward +∞):
`Math.Floor(x * 10000 + 0.5m) / 10000`. Every function that reads the clock in JS takes `now` as a parameter.

**`Rows.cs` rules.**
- Meter statistics: for each meter `statistics(meter, readings, used)` gives hourly points with `sum`; the cost points the
  same under `<source>:<key>_kosten` (`zaehler:strom`, `zaehler:waerme`, `wasser:bad_kalt`, …).
- A day row exists only for a local day that has at least one point. Its `change` = the last `sum` in that day minus the last
  `sum` before the day starts (not "the day before": days after a `neu` reading have no noon points). No zero rows after the
  last reading.
- Sensor ids: hour rows straight from `sensor_hour`; day rows are their sum per local day; a sensor without any hour has no rows.
- Windows exactly as `www/year-card.js` asks the recorder: day rows for [1 Jan of year-1, 1 Jan of year+1), hour rows for
  [1 Dec of year-1, 10 Jan of year+1), solar day rows from 2020-01-01 (read the card for the exact ids and bounds, and copy
  them into `Rows.cs` with a comment naming the card line). The year page passes these windows, never the full history,
  because `averages`, `expected`, `intervals` and the check table depend on them.

**Golden test (proof of the port).** Builder 1 writes `cli/golden.mjs` in ha-zaehler, run with `TZ=Europe/Berlin` and a frozen
`Date.now` (2026-12-11T12:00 local). Input: `test/sample.mjs` plus made-up readings for the five meters over 2025-2026 with a
price change, a replaced meter (`neu`), electricity with `sensorSince`, a reading at 23:30 local, readings on both 2025 DST
days; made-up sensor hours (import, export, solar, one device). It builds the rows by the rules above and writes `golden.json`
with inputs and the results of every function in the table (including `expected`, `intervals`, `yearUse`, `latestFor`,
`powerCost`, `parseValue`, `normSerial`, `categories`, `costs`, `without`; `check` in five cases: ok, smaller, too much per day,
new meter, serial; `validate` with one good and two bad configs) for the years 2025, 2026 and the plan year 2027. The C# tests
read the same file (`tests/HomeUtilities.Tests/Golden/golden.json`) and match to 0.01 for money and 0.001 for values.
All data is made up (C-06). Because `golden.mjs` re-states `Rows.cs`, the real check of the rows is section 5.

## 5. Import (milestone 1, owner only)

- ha-zaehler gets `./cli/zaehler.py export --out <file>.local.json`: readings, config, the hourly `change` of every sensor id in
  the config from 2020-01-01, and Home Assistant's own day rows for every `categories()` id (`zaehler:*`, `wasser:*`,
  `*_kosten`) from 2020-01-01. The chief runs it (builders never touch Home Assistant); the file is private and stays
  outside every repository.
- Page `/import` (permission `base.settings`, StepUp as todo's calendar import): `FileDrop` with `MaxBody` 32 MiB (say the size
  on the page). The parsed file goes into `import_pending` (owner's id, expires after 1 hour, deleted after apply or cancel,
  never logged). Preview: readings per meter (new, already there, skipped because deleted in the app, duplicates), sensor ids
  and hours, config check, and the **row check**: the app's year totals per `categories()` id against Home Assistant's day
  rows from the file, every difference above 0.01 listed. Button "Übernehmen" writes in one transaction.
- Rules: imported readings replace earlier `import` readings; a reading in `reading_deleted` is skipped; a reading whose
  meter and time already exist is skipped; a `hand`/`photo` reading in the app with the same meter, a value within 0.001 and
  less than 2 hours apart from an imported one is a duplicate and is removed in favour of the imported one (shown in the
  preview). A second import of the same file changes nothing.

## 6. Pages (German, base components; 375 px first; no inline styles, SEC-02)

| Route | Permission | Content |
| --- | --- | --- |
| `/` "Jahr" | `readings.read` | the year page of the cards, section by section: "Das zahlst du noch" (`payments`), year `Tabs` (years with data plus the plan year), per meter a tile (`NumberTrio`/`HeroCard`: use, cost, change against last year; the two year bars with base `Meter`), "Im Vergleich zu anderen" (`Meter`), "Monat für Monat" (`FormSegmented` for € / each meter; month bars), "Hausabrechnung" (`Table`), "Dein Solar", "Zählerstände und Kontrolle" (`Table`). Texts as in `www/year-card.js`, with the fixes of 2026-12-11 (no "Shelly", solar without measurement). |
| `/ablesen` "Ablesen" | `readings.write` | per meter: last value, date, "+x in n Tagen", for electricity "Heute etwa … kWh (gemessen seit dem Foto)" when sensor hours exist; form: meter (`FormSegmented`), value (`NumberBox`), date and time (two `FormControl`s, default now), details "Zählernummer" and "Neuer Zähler eingebaut"; the `check` messages (block or warn as in the card); "Speichern". "Letzte löschen" with confirmation, as in the card. |
| `/import` | `base.settings` | section 5 |

Roles: `admin` (the owner) holds all; `member` holds `readings.read` and `readings.write`.

**As built (step 2b).** The month bars are base `Chart` with `ChartKind.Bars` (base 2.0.0), no stopgap. The code is in `src/HomeUtilities/Pages/Year/`
(`YearModel` builds every figure from the store's data with the logic, pure and tested against `golden.json`; `YearSections` writes the cards) and
`Pages/Read/` (`ReadModel` is the overview and the check before saving; `ReadPage`, and `ReadDeletePage` for the question before "Letzte löschen").
Where the page differs from the card, each with its reason:
- The year and the month chart are chosen in the address (`/?year=2026&pick=strom`), so the page works without script (PAGE-01) and keeps its choice on reload. The choice of the chart is a `Capsule` of links, not a `FormSegmented`: six choices do not fit side by side at 375 px, and a form would need a button.
- The card's tap on a month is not built: the `Chart` shows every value of a month in its tip and in its table for a screen reader. The running month is named in a note.
- Water is shown in litres, rounded to 100 litres, as the card did; the chart takes the litres.
- A saved reading leads back to `/ablesen` with a hint; a warning of the check (not a block) is shown with a tick "Die Zahl stimmt, trotzdem speichern", and saves only after it.
- The value of a reading is a `FormControl` (text with the decimal keypad): base `NumberBox` only shows a number.
- Texts that said "Foto" now say "Ablesung" while the app has no photo (milestone 2).

## 7. Later milestones (not built now)

- **M2:** photo with AI (Home Assistant's AI Task through the bridge until base sends images), the reminder through base's
  `notifier.SendAsync` (base delivers it to each person's phones as they set it), a settings page for prices and fees.
- **M3:** the Home Assistant bridge (base or JulOS part when it exists, else a stopgap): sensor hours in, meter statistics and
  costs out to the Energy dashboard, as `cli/zaehler.py rebuild` does now. Then the cards are switched off.
- **M4:** capability `utilities.payments` v1 for finance (finance pulls with a pair key, daily; agreed with the finance chief
  2026-12-11): `items[{id (stable), kind: advance | back_payment | credit, label, amount (decimal string, out negative),
  currency, due (one-off), estimate (bool, true until the bill is in; the exact amount later under the same id),
  cycle: "monthly" + from (+ until when replaced) for the house fee}]`. The shape goes to the finance chief for one
  confirmation before it is built.

## 8. Builders and order (Sonnet, one after the other; heavy steps through `devq nice -n 10`)

1. **Builder 1, logic:** repository from `new-app.sh`, template example removed, `Logic/` with all ports and `JsTime`,
   `cli/golden.mjs` in ha-zaehler (own branch there), golden tests. No pages, no database.
   Done: `base/tools/check.sh --quick` green; every function in the table of section 4 has a golden comparison for 2025,
   2026 and 2027.
2. **Builder 2a, data and import:** migrations, `zaehler.py export` (written and unit-tested with a fake, not run),
   `import_pending`, `/import` with preview, row check and apply, roles, the DECISIONS sentence.
   Done: check green; importing a made-up export file built from the golden data twice gives the same database.
3. **Builder 2b, pages:** `/` and `/ablesen`, `MonthBars`.
   Done: check green with walkthrough; with the made-up import the page shows the `golden.json` figures for
   `yearFigures`, `months` and `payments`.
4. **Opus check (the chief):** diff review; the chief runs the real export, imports it into a local probe, reads the row
   check; the app at 375 px and 1440 px, light and dark. Then merge into `dev`, dev tag `v0.1.0-dev.1`, store entry,
   install on the server.

Probe containers carry `--label agent.chat=home-utilities` (Compose `-p probe-home-utilities`) and are removed afterwards.
