# Home Utilities (Zähler as a base app): scope, agreed 2026-12-11

Way A of `docs/JULOS-PLAN.md` in `ha-zaehler`: a base app from the JulOS store, Home Assistant as a data partner. The owner agreed to the decisions below on 2026-12-11.

## What the app does (everything the cards do today)

1. **Take a reading:** photo (camera or gallery, date from the photo), AI reads the number, the owner confirms; by hand as a fallback; checks against the last reading (smaller, too large per day, new meter, serial number); delete the last reading.
2. **Year page:** use and cost per meter, compared with the same days of the year before; water in litres; electricity grid and solar apart; month by month in euro, kWh or litres.
3. **Money:** open bills, estimate of the next house statement, monthly fee, preview of next year from the budget.
4. **Solar:** how much of the system has paid for itself.
5. **Home Assistant:** sensors in (electricity, solar, washer), meter statistics and costs out to the Energy dashboard.
6. **Reminder** once a month on a Saturday.
7. **Settings** (prices, bills, sensors) as data, today edited by an AI chat with the command line.

## Decisions of the owner (2026-12-11)

- **Name and repository:** `home-utilities` ("Home Utilities"), a new private repository from `base/scripts/new-app.sh`; the pages stay German. `ha-zaehler` keeps the cards until the switch and is then archived.
- **People:** the household; everyone signed in sees the same home and may take readings, only the owner changes prices and bills.
- **First milestone:** import of the readings and settings from Home Assistant, the year page read-only, readings by hand. Photos with AI and the Home Assistant bridge follow; the cards keep running until then.
- **Reminder:** a push message from the app itself or through JulOS, as each person has set it.
- **Finance:** Home Utilities computes use and the house statement; finance gets the money side (open payments, house fee, electricity cost) as expenses. The interface is agreed with the finance chief.
- **Settings:** a settings page for prices and fees; bills stay a job for the AI chat with the command line at first (proposal, not asked).

## Decisions of the owner (2026-12-13)

- **First release v0.1.0** comes only with the photo with AI and the monthly reminder, plus a settings page for prices and fees (milestones 1 and 2 together); the Home Assistant cards keep running until the bridge (milestone 3).
- **Real data:** the export is built in `ha-zaehler`; the chief runs it once with the access the cards already use; the file stays private outside every repository.
- Pictures of every page go to the owner before the release.

## Out of scope for now

Other homes or tenants, meters other than the five of today, export to tax or bookkeeping tools.

## Waiting for base (reported to the JulOS chief, 2026-12-11)

Bar chart and camera capture (next base batch); AI with an image and the Home Assistant link (own plan with the owner). The app is planned so these plug in when they arrive.
