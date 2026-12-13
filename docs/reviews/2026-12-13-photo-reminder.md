# Review 2026-12-13: photo logic and monthly reminder (Fable, read-only)

1. `Logic/MeterPhoto.cs:64-71` Guess: kind `kalt` gives `bad_kalt` although two meters are `kalt` (`bad_kalt`, `keller`); the card returns "" unless exactly one meter has the kind (reading-card.js 202-208). Medium, high confidence. The plan asked for the wrong rule.
2. `Service/ReminderSender.cs:30-39`: month committed before the sends; one failing send stops the rest for the whole month. Medium, high.
3. `Workers/ReminderWorker.cs:23,27`: an OperationCanceledException not from stoppingToken ends the worker (same pattern as base's BinPurgeWorker). Low, medium.
4. `Logic/MeterPhoto.cs:45-54` Parse: duplicate JSON keys may throw ArgumentException instead of `photo.bad_answer`. Low, low (unverified on net10).
5. `Logic/Exif.cs:48-49`: offset >= 0x80000000 cast to negative int reads backwards; JS returns null. Low, high.
6. `Logic/Exif.cs:36-39`: the stamp is not checked as a date (`2024:99:99 99:99` passes); the 2d2 caller must parse and compare with now. Low, high.

Not covered by tests: blocked, invited or unconfirmed persons in ReminderTests.
