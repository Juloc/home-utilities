-- the months for which the monthly reminder to read the meters was sent (docs/PLAN-v0.1.md, 2e): the insert comes first, so two servers or a restart never send twice
create table reminder_sent (
  month   text primary key check (month ~ '^[0-9]{4}-[0-9]{2}$'), -- YYYY-MM in Europe/Berlin
  sent_at timestamptz not null
);
