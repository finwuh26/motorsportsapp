# Security

Report suspected vulnerabilities privately through [GitHub private vulnerability reporting](https://github.com/finwuh26/motorsportsapp/security/advisories/new) when enabled. If it is unavailable, open a public issue requesting a private contact channel and omit technical details. Include the version and impact in the private report. Remove credentials, usernames, personal data and session downloads from attachments.

Security fixes target the current development branch and the latest supported release when a stable release exists. The app has no credential storage, reporting endpoint or telemetry collector. Cached provider feeds and bounded diagnostics stay in your Windows user profile. Only explicit requests contact the providers in [the data policy](docs/DATA-SOURCES.md).

See [verification](docs/VERIFICATION.md) for advisory and history-scan coverage, and [the update protocol](docs/UPDATES.md) for signing requirements.
