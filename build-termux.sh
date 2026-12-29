#!/bin/bash

# Build/publish helper for Termux on Android ARM64 (Jellyfin 12.4 / .NET 10).
# Requires: pkg install dotnet-sdk-10.0

set -e

export DOTNET_GCHeapHardLimit=1C0000000

dotnet publish FmhyPlugin/FmhyPlugin.csproj -c Release -o dist/FmhyPlugin -m:1
cp FmhyPlugin/meta.json dist/FmhyPlugin/meta.json
find dist/FmhyPlugin -maxdepth 1 -type f \( -name 'Jellyfin.*.dll' -o -name '*.pdb' \) -delete
echo "Published to dist/FmhyPlugin"
