#!/usr/bin/env bash
set -euo pipefail
root=${1:?Provide a directory for the NSIS 3.11 compiler}
mkdir -p "$root"
cd "$root"
base=https://deb.debian.org/debian/pool/main/n/nsis
curl --fail --silent --show-error --location "$base/nsis_3.11-1_amd64.deb" --output nsis.deb
curl --fail --silent --show-error --location "$base/nsis-common_3.11-1_all.deb" --output nsis-common.deb
sha256sum --check <<'HASHES'
e6eb6ffb70f0df09e95dedb2d2cf55ad3c2679f7c2ae357d0c00cc4c83178690  nsis.deb
103a3284c1a5356efa0aba90fdfc391c3cde8e7df8726377cef0f98471584047  nsis-common.deb
HASHES
dpkg-deb --extract nsis.deb .
dpkg-deb --extract nsis-common.deb .
