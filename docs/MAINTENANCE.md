# Maintenance

Pull requests run the Windows desktop smoke test and installer smoke test. Changes to the maintenance workflow or probe also run Linux regression tests and the dependency audit.

The scheduled maintenance workflow runs weekly on Tuesday at 08:23 UTC once it is on the default branch. It checks the locked dependency graph for advisories and exercises known public OpenF1 and Jolpica archive contracts and Open Live Timing public reads with the same rate-limited transport the app uses. The probe also round-trips the recorded session into the local offline library. No paid access token is needed. A provider outage or changed contract can cause a failed check and should be reviewed alongside the runner logs.

These jobs use standard hosted runners on the public repository. Workflow permissions allow reads, and the workflow produces no releases. Dependabot checks NuGet dependencies and GitHub Actions monthly.

Run the archive check with `dotnet run --project tools/Probe -c Release -- --public-apis` and the public timing check with `dotnet run --project tools/Probe -c Release -- --public-club`.

[Workflow](../.github/workflows/maintenance.yml) · [Public API method and rate limits](DATA-SOURCES.md) · [GitHub schedule behavior](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#schedule)
