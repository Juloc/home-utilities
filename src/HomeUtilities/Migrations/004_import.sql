-- a parsed import file waiting for "Übernehmen": the owner's only, expires after one hour, deleted after apply or cancel, never logged
create table import_pending (
  id         uuid primary key,
  created_by uuid not null,
  created_at timestamptz not null,
  payload    jsonb not null
);
