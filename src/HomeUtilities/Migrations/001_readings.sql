-- Home Utilities (docs/ARCHITECTURE.md, section 3): the meter readings of the household. Names and units of the meters come only from Logic/Meters.cs.
create table reading (
  id         uuid primary key,
  meter_id   text not null check (meter_id in ('bad_kalt', 'bad_warm', 'keller', 'waerme', 'strom')),
  taken_at   timestamptz not null,
  value      numeric(18, 6) not null,
  new_meter  boolean not null default false,
  serial     text null,
  source     text not null check (source in ('hand', 'photo', 'import')),
  created_by uuid null,
  created_at timestamptz not null default now(),
  unique (meter_id, taken_at)
);

-- a reading deleted in the app: an import never brings it back
create table reading_deleted (
  meter_id   text not null,
  taken_at   timestamptz not null,
  deleted_at timestamptz not null,
  deleted_by uuid null,
  primary key (meter_id, taken_at)
);
