-- the hourly change of every Home Assistant statistic the config names (power.import, export, importCost, exportCredit, rawImport, rawExport, solar, devices[].use/.cost)
create table sensor_hour (
  statistic_id text not null,
  start        timestamptz not null,
  change       numeric(18, 6) not null,
  primary key (statistic_id, start)
);
