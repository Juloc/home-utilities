# Review 2026-12-13: data and import (Fable, read-only)

Paths under `src/HomeUtilities/`. Known and planned, not a finding: own connections of HomeStore (slice 2f).

1. `Data/Import/ImportPlan.cs:72-81`: hand reading H at time T of file reading F1, F2 within 2 h and 0.001 of H: F1 skipped, H deleted as duplicate of F2, no reading at T; a second import then inserts F1 (breaks "second import changes nothing"). Medium, sure.
2. `Data/Import/ImportFile.cs:56-57,84-85`: `Format`/`Version` default to the valid values, so a file without them passes. Medium, sure.
3. `ImportFile.cs:38,98`: a reading without `v` becomes 0. Low-medium, sure.
4. `Logic/JsTime.cs:29`: `"0000-01-01"` → `DaysInMonth(0)` throws → 500 instead of `bad_reading`. Low, sure.
5. `Service/Import/ReadImport.cs:29-31` + `RowCheck.cs:27-28,41`: row check runs with an invalid config; a bad price date throws FormatException → 500 instead of the config errors. Medium, likely.
6. `RowCheck.cs:39-42` + `ImportFile.cs:118`: day points from 1970 to 9999 → thousands of years computed, year 9999 throws. Low, sure.
7. `ImportFile.cs:81,104,116`, `ImportPage.cs:60-63`: limits checked after full deserialization; 32 MiB can cost hundreds of MB. Low, likely.
8. `StoreImport.cs:37`: `\u0000` in `exported` or config strings → jsonb error → 500. Low, likely.
9. `StoreImport.cs:36`: expired pending files are only deleted at the next upload; the household's data stays in the table and in backups. Low, sure.
10. `ImportPlan.cs:60`: readings keyed by millisecond, stored at microsecond; two within one ms throw. Low, unsure.
