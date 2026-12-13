#!/usr/bin/env python3
"""Makes Fixtures/export.made-up.json (the made-up export file, docs/IMPORT-FORMAT.md) from the inputs of Golden/golden.json.
All data is made up (C-06). The day rows stand in for Home Assistant's own: they are the rows the JavaScript of the cards (the golden file's `years`) calculated.
Run: python3 -I make-export.py  (from this folder). A test checks that the committed file still matches the golden file."""
import json
from datetime import datetime, timezone
from zoneinfo import ZoneInfo

golden = json.load(open("../Golden/golden.json", encoding="utf-8"))
berlin = ZoneInfo("Europe/Berlin")


def instant(t):
    """Date.parse of the cards: an offset is that instant, a time without one is local time in Berlin (the first of two when the clocks go back)."""
    if t.endswith("Z") or "+" in t[10:] or "-" in t[10:]:
        d = datetime.fromisoformat(t.replace("Z", "+00:00"))
    else:
        d = datetime.fromisoformat(t).replace(tzinfo=berlin, fold=0)
    return d.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.") + "%03dZ" % (d.microsecond // 1000)


readings = {}
for meter, rows in golden["readings"].items():
    readings[meter] = []
    for i, r in enumerate(rows):
        item = {"t": instant(r["t"]), "v": r["v"]}
        if r.get("neu"):
            item["neu"] = True
        if meter == "strom" and i == 0:
            item["serial"] = "AB 12"
        readings[meter].append(item)

days = {}
for year in golden["years"].values():
    for sid, rows in year["rows"]["days"].items():
        for start, change in rows:
            days.setdefault(sid, {})[start] = round(change, 6)

out = {
    "format": "home-utilities-export",
    "version": 1,
    "exported": "2026-12-11T12:00:00Z",
    "readings": readings,
    "config": golden["config"],
    "sensors": {sid: [[h["start"], h["change"]] for h in rows] for sid, rows in golden["sensorHours"].items()},
    "days": {sid: [[s, c] for s, c in sorted(rows.items())] for sid, rows in sorted(days.items())},
}
with open("export.made-up.json", "w", encoding="utf-8") as f:
    json.dump(out, f, ensure_ascii=False, separators=(",", ":"))
    f.write("\n")
