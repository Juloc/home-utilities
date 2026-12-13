-- the settings of the home: exactly the shape of zaehler_config (ha-zaehler docs/DATA.md); every write keeps the old doc in the history first
create table home_config (
  id         int primary key check (id = 1),
  doc        jsonb not null,
  updated_at timestamptz not null,
  updated_by uuid null
);

create table home_config_history (
  id       bigserial primary key,
  doc      jsonb not null,
  saved_at timestamptz not null,
  saved_by uuid null
);
