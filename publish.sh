#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "$0")"
desktop=src/MotorsportsApp.Desktop/MotorsportsApp.Desktop.csproj
flags=(-p:BuildPortable=true -m:1 -p:BuildInParallel=false)
dotnet restore "$desktop" --locked-mode "${flags[@]}"
dotnet publish "$desktop" -c Release --no-restore "${flags[@]}" -o artifacts/portable
if command -v makensis >/dev/null 2>&1; then
  version=$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' Directory.Build.props)
  makensis -NOCD "-DVERSION=$version" packaging/Workbench.nsi
fi
