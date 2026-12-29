#!/bin/bash

# Build script for FMHY Free Movies Jellyfin 12.4 plugin

set -e

PROJECT_DIR="FmhyPlugin"
DIST_DIR="dist/FmhyPlugin"
ZIP_PATH="dist/FmhyPlugin.zip"

echo "=== FMHY Free Movies Plugin Build Script ==="
echo ""

rm -rf dist

echo "Publishing plugin..."
dotnet publish "$PROJECT_DIR/FmhyPlugin.csproj" -c Release -o "$DIST_DIR"

echo "Copying meta.json..."
cp "$PROJECT_DIR/meta.json" "$DIST_DIR/meta.json"

# Keep server-provided assemblies and debug symbols out of the distributable.
find "$DIST_DIR" -maxdepth 1 -type f \( -name 'Jellyfin.*.dll' -o -name '*.pdb' \) -delete

echo "Creating zip package (files at zip root)..."
(cd "$DIST_DIR" && zip -r -9 "../$(basename "$ZIP_PATH")" .)

echo ""
echo "=== Build Complete ==="
echo "Plugin files: $DIST_DIR"
echo "Plugin package: $ZIP_PATH"
echo ""
echo "Install on Termux:"
echo "  mkdir -p ~/.local/share/jellyfin/plugins/FmhyPlugin"
echo "  cp $DIST_DIR/* ~/.local/share/jellyfin/plugins/FmhyPlugin/"
echo "  chmod -R u+rwX,go+rX ~/.local/share/jellyfin/plugins/FmhyPlugin"
echo "  restart Jellyfin"
