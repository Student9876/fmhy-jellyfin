# FMHY Free Movies Jellyfin Plugin

A Jellyfin plugin that lists free movie sources curated from [fmhy.net](https://fmhy.net) and provides a browse/search UI with external stream links. Source list inspired by FMHY; see [Credits](#credits).

## Requirements

- **Jellyfin 12.4** (plugin ABI `12.4.0.0`, server and web)
- **.NET 10** (Jellyfin 12 ships the .NET 10 runtime)
- Plugin GUID: `a1b2c3d4-e5f6-7890-abcd-ef1234567890`

This plugin targets Jellyfin 12.4 only. It is not compatible with Jellyfin 10.x or 11.x.

## Installation (Termux / Linux)

1. Download or build `FmhyPlugin.zip`.
2. Extract into a **plugin subfolder** under your Jellyfin plugins directory. For Termux that is:

   ```bash
   PLUGIN_DIR="$HOME/.local/share/jellyfin/plugins/FmhyPlugin"
   mkdir -p "$PLUGIN_DIR"
   # copy the contents of the zip (FmhyPlugin.dll, HtmlAgilityPack.dll,
   # FmhyPlugin.deps.json, meta.json, optionally FmhyPlugin.pdb) into $PLUGIN_DIR
   chmod -R u+rwX,go+rX "$PLUGIN_DIR"
   ```

   The folder layout must be:

   ```text
   ~/.local/share/jellyfin/plugins/FmhyPlugin/
   ├── FmhyPlugin.dll
   ├── HtmlAgilityPack.dll
   ├── FmhyPlugin.deps.json
   ├── meta.json
   └── FmhyPlugin.pdb   (optional)
   ```

   Jellyfin only discovers plugin **subdirectories**; do not place the DLLs directly in `~/.local/share/jellyfin/plugins/`. Remove any stale loose files from that directory.

3. Restart Jellyfin.
4. Confirm **Dashboard → Plugins → FMHY Free Movies** shows **Active**, version `1.0.1.0`.

### Where to find the pages

- Configuration: `/web/ConfigurationPage?name=fmhy_configuration`
- Browse: `/web/ConfigurationPage?name=fmhy_browse`

In Jellyfin 12's React web client, plugin main-menu entries are not a first-class feature, so open the pages directly if they do not appear in the navigation menu.

## Configuration

The configuration page lets you:

- Enable/disable individual sources, with **Enable Recommended** using the curated default subset
- Adjust request timeout (3–60s), max results per source, cache duration, user agent, and optional HTTP proxy
- Save settings with **Save Configuration** (persisted via `POST /FmhyPlugin/Configuration`)

If no configuration has been saved, the plugin uses a curated default subset of 20 legal/archive-oriented sources (Tubi, Plex, Pluto, Internet Archive, Library of Congress, etc.) instead of all 458 listed sources.

### API endpoints

| Endpoint | Method | Description |
|---|---|---|
| `/FmhyPlugin/Sources` | GET | All available sources |
| `/FmhyPlugin/Sources/Enabled` | GET | Enabled sources |
| `/FmhyPlugin/Sources/Recommended` | GET | Curated default-enabled source ids |
| `/FmhyPlugin/Search?query=&page=&pageSize=` | GET | Concurrent bounded search (partial results on timeout) |
| `/FmhyPlugin/Featured` | GET | Featured items from the first 10 enabled sources |
| `/FmhyPlugin/Category/{category}` | GET | Items by category |
| `/FmhyPlugin/Categories` | GET | Available categories |
| `/FmhyPlugin/StreamLinks/{sourceId}/{movieId}` | GET | Constructed stream links for an item |
| `/FmhyPlugin/Configuration` | GET/POST | Read/update plugin configuration |

## Building from source

Requires the **.NET 10 SDK**.

### PC / Linux / CI

```bash
dotnet publish FmhyPlugin/FmhyPlugin.csproj -c Release -o dist/FmhyPlugin
cp FmhyPlugin/meta.json dist/FmhyPlugin/meta.json
# remove server assemblies/symbols if present
find dist/FmhyPlugin -maxdepth 1 -type f \( -name 'Jellyfin.*.dll' -o -name '*.pdb' \) -delete
```

Or use the scripts:

```bash
./build.sh        # publishes, adds meta.json, zips files at zip root -> dist/FmhyPlugin.zip
./build.bat       # Windows equivalent
```

### Termux (Android ARM64)

```bash
pkg install dotnet-sdk-10.0
./build-termux.sh
```

`build-termux.sh` sets `DOTNET_GCHeapHardLimit=1C0000000` and builds with `-m:1`. The output is architecture-independent managed IL, so it can also be built on a PC and copied to the phone.

The published folder contains `FmhyPlugin.dll`, `HtmlAgilityPack.dll`, `FmhyPlugin.deps.json`, `meta.json` (and optionally `FmhyPlugin.pdb`), and must not contain `Jellyfin.Controller.dll`, `Jellyfin.Model.dll`, or `Jellyfin.Common.dll`.

## Known limitations

- **No in-Jellyfin playback integration.** Stream links open external watch URLs in a new browser tab; the plugin does not implement a Jellyfin media source provider or in-player streaming.
- **Endpoints are anonymous.** No `[Authorize]` attributes are applied to the plugin API in this release. Anyone who can reach the Jellyfin server can read/save plugin configuration and call the source endpoints. This is a security TODO for a future pass (add authorization policies and update the plugin pages to send the modern `Authorization: MediaBrowser Token="..."` header).
- **Scraping is generic and best-effort.** Each source is queried with generic HTML selectors; many sources may return no results, block requests, or require sign-in/geo availability. Search is bounded to ~25 seconds overall and 8 concurrent sources; partial results are flagged in the UI.
- **Default sources are a curated subset.** Only 20 legal/archive-oriented sources are enabled by default; the rest of the 458-source list can be enabled manually in configuration.
- Search result links are constructed as `<source>/watch/<movieId>` and are not verified stream manifests.

## Credits

- [FMHY](https://fmhy.net) for the source directory
- [Jellyfin](https://jellyfin.org) for the media server

## License

MIT — see [LICENSE](LICENSE).
