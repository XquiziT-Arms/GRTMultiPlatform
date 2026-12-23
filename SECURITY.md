# Security

If you find a security problem in GRTMultiPlatform (for example in the update check, the plugin connection, or how
it reads files), please report it privately, not in #bugs or a public issue:

- On GitHub: the **Security** tab of this repo ▸ **Report a vulnerability**. Only the maintainers see the report.
- Or send a direct message to an admin on the GRTMultiPlatform Discord (https://discord.gg/ngujG5n2au).

Say which version you used (in the window title), your OS, and how to reproduce it. We'll reply there, fix it in the
next release, and credit you in the changelog if you want.

Only the latest release gets fixes.

## Checking a download

Each release has a `SHA256SUMS` file next to its zips (from 1.1.17 on). Releases are immutable: once published,
their files and tag can't be changed. To check a zip, put it in a folder with `SHA256SUMS` and run
`shasum -a 256 -c SHA256SUMS --ignore-missing` (macOS, Linux) or `Get-FileHash <zip>` (Windows PowerShell) and
compare the hash with its line in `SHA256SUMS`.
