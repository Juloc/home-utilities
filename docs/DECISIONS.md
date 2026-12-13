# Decisions

Small decisions made while building, one sentence each with its reason. Newest last.

1. **Readings, settings and sensor hours belong to the household, not to one person (DATA-03):** everyone with `readings.read` sees them and only `base.settings` changes settings, because one home has one set of meters. The statements of the data layer therefore name no owner; a write only remembers who made it (`created_by`, `deleted_by`, `updated_by`).
2. **Only the pending import file names its owner (`import_pending.created_by`):** a parsed export is a person's work in progress, so only its owner can see or apply it, and another person's id is "not found".
