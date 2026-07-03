# Data export schema file

`pac data export` (and `PowerPlatformExportData@2`) require a **schema file** that
declares which tables and columns to export. It is not something this repo can
generate for you - it describes your specific configuration/reference data.

## Create it once

Use the Configuration Migration Tool (ships with the Dataverse SDK, or via
`pac tool cmt`), select the tables that hold your configuration/reference data
(the rows you want a DR snapshot of - not transactional data), and save the schema.

Commit the result here as `data-schema.xml`. The
[data-snapshot.yml](../data-snapshot.yml) pipeline reads it from
`pipelines/config/data-schema.xml`.

## Scope guidance

- Include: setup/reference tables, configuration entities, mapping tables - data
  that is edited rarely and is painful to reconstruct.
- Exclude: high-volume transactional tables. This is a config snapshot for DR and
  drift tracking, not a full environment backup (system backups already cover that).
