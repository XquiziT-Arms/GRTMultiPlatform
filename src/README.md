# GRTMultiPlatform source

- `Grt.App`: the GRTMultiPlatform desktop app (Avalonia): tabs, input groups, results, chart, database picker, plugin
  host. Exe `GRTMultiPlatform`; `--db`, `--plugins`, files to open. Packaging (zips per platform):
  `packaging/grtmultiplatform/README.md`.
- `Grt.Engine`: the internal-ballistics engine.
- `Grt.Core`: loads, databases, imports and exports.
- `Grt.DbCodec`: reads and writes the database file format (encrypted SQLite, 1024-byte pages).
- `Grt.Delta`: compares two databases (row-level differences).
- `Grt.PluginHost`: runs plugins.
- `Shared`: files linked into more than one project.
