#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "$0")"
dotnet restore MotorsportsApp.slnx --locked-mode -m:1 -p:BuildInParallel=false
dotnet build MotorsportsApp.slnx -c Release --no-restore -m:1 -p:BuildInParallel=false
