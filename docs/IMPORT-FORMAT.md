# The export file of Home Assistant (format version 1)

What `ha-zaehler` writes (`./cli/zaehler.py export --out <file>.local.json`) and the page `/import` of Home Utilities reads. The file is private data of the household: it stays outside every repository. The reader is `src/HomeUtilities/Data/Import/ImportFile.cs`; this page and that class are the one definition. At most 32 MiB.

```json
{
  "format": "home-utilities-export",
  "version": 1,
  "exported": "2026-12-13T10:00:00Z",
  "readings": {
    "strom":    [ { "t": "2025-01-04T10:00:00", "v": 12000, "neu": false, "serial": "AB 12" } ],
    "bad_kalt": [ ]
  },
  "config": { "prices": { }, "power": { } },
  "sensors": {
    "sensor.import": [ [1784498400000, 0.15], [1784502000000, 0.2] ]
  },
  "days": {
    "zaehler:strom": [ [1735686000000, 3.25] ],
    "wasser:bad_kalt_kosten": [ ]
  }
}
```

| Key | Meaning |
| --- | --- |
| `format`, `version` | Must be `home-utilities-export` and `1`. Another version is refused, not guessed. |
| `exported` | When the file was made (text, shown in the preview). Optional. |
| `readings` | Per meter id (`bad_kalt`, `bad_warm`, `keller`, `waerme`, `strom`) the readings as they stand in `zaehler_readings`: `t` the time, `v` the value (0 up to 10^12), `neu` true when the meter was replaced (optional, false), `serial` the serial number (optional, at most 64 characters). A meter that is not named is not touched by the import. |
| `t` | An ISO 8601 date and time. With `Z` or an offset it is that instant; without one it is local time in `Europe/Berlin`, as `Date.parse` reads it in the cards; a date alone is UTC midnight. The app stores the instant. |
| `config` | The settings doc, exactly the shape of `zaehler_config` (ha-zaehler `docs/DATA.md`). Optional: without it the saved settings stay. |
| `sensors` | Per Home Assistant statistic id the hourly `change` as `[start, change]`: `start` is the full hour in milliseconds since 1970 (UTC, a whole number divisible by 3 600 000), `change` a number. Every id the config names (`power.import`, `export`, `importCost`, `exportCredit`, `rawImport`, `rawExport`, `solar`, `devices[].use` and `.cost`), from 2020-01-01. |
| `days` | Per `categories()` id (`zaehler:*`, `wasser:*`, `*_kosten`, and the sensor ids) Home Assistant's own day rows as `[start, change]`: `start` is the start of the local day in milliseconds since 1970. Used only for the row check; never stored. |

Unknown keys are ignored. Limits: 100 000 readings, 3 000 000 points in `sensors` and `days` together, 200 ids per section.

## What the import does with it

- A reading whose meter and time are in `reading_deleted` (deleted in the app) is skipped and never comes back.
- A reading whose meter and time already exist is skipped. When the stored one has the source `import`, the file wins: value, `neu` and serial are brought up to date.
- Readings of a meter that the file names and that were imported earlier but are no longer in the file are removed: the file replaces the earlier import.
- A reading entered by hand or photo with the same meter, a value within 0.001 and less than two hours from a reading of the file is a duplicate; it is removed for the imported one. Two readings of the file at one time count as one.
- Sensor hours are written by statistic id and hour (new ones added, changed ones updated, others kept). The settings go in only when they differ, and the old doc is kept in `home_config_history` first.
- Importing the same file a second time changes nothing.
- The preview shows all of this per meter and a row check: the app's year total per `categories()` id (made from the readings and sensor hours as they will be after the import) against the sum of the file's `days`; every difference above 0.01 is listed. "Übernehmen" writes everything in one transaction. The parsed file waits in `import_pending` for one hour, only for the person who uploaded it, and is deleted after "Übernehmen", "Abbrechen" or the next upload. It is never logged.
