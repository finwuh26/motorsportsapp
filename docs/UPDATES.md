# Verified update protocol

The current tooling creates unsigned development executables and installers. The application performs no update checks or installations.

The verifier expects a UTF-8 stable-channel JSON manifest with `schema` set to 1, a three-component `version`, the exact platform installer filename in `payload`, byte `size`, and a hexadecimal `sha256`. A detached ECDSA P-256/SHA-256 signature uses the 64-byte IEEE P1363 representation over the exact manifest bytes. The public verification key must be pinned in the shipped client. Reject equal or lower versions, malformed filenames, mismatched lengths, and changed hashes. The tests use an ephemeral key.

A future updater should check a fixed publisher HTTPS origin when enabled by the user. Download into a private staging location, verify length and digest before displaying an install action, and verify again at the installer handoff. Keep signer keys outside the repository and CI jobs that execute untrusted pull request code. Document key rotation and signing provenance when a channel is provisioned.
