# FMHY Free Movies Jellyfin Plugin

A Jellyfin plugin that lists free movie sources curated from [fmhy.net](https://fmhy.net) and provides a browse/search UI with external stream links. Source list inspired by FMHY; see [Credits](#credits).

## Requirements

- **Jellyfin 12.4** (plugin ABI `12.4.0.0`, server and web)
- **.NET 10** (Jellyfin 12 ships the .NET 10 runtime)
- Plugin GUID: `a1b2c3d4-e5f6-7890-abcd-ef1234567890`

This plugin targets Jellyfin 12.4 only. It is not compatible with Jellyfin 10.x or 11.x.

Content comes from API adapters (Internet Archive, Wikimedia Commons); FAST/streaming sites and other classics sources are directory links to their external sites and are not scraped.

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
| `/FmhyPlugin/SourceLinks?category=` | GET | Directory links for enabled non-adapter sources (external sites) |
| `/FmhyPlugin/SourceLinks/{sourceId}` | GET | External link details for one source |
| `/FmhyPlugin/Search?query=&page=&pageSize=` | GET | Concurrent bounded search across adapter sources (partial results on timeout) |
| `/FmhyPlugin/Featured` | GET | Featured items from enabled adapter sources (Internet Archive, Wikimedia Commons) |
| `/FmhyPlugin/Category/{category}` | GET | Items by category from adapter sources |
| `/FmhyPlugin/Categories` | GET | Available categories |
| `/FmhyPlugin/StreamLinks/{sourceId}/{movieId}` | GET | Real stream/download links for adapter sources; external site link for directory sources |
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

### Smoke test against a running server

```bash
./tests/smoke.sh http://127.0.0.1:8096
```

This checks `/FmhyPlugin/Categories`, `/FmhyPlugin/Sources`, directory `SourceLinks`, `/FmhyPlugin/Featured` (expects real Internet Archive / Wikimedia Commons titles and rejects site chrome such as "Hoopla logo", "Logo loading", or "Open Menu"), `/FmhyPlugin/Search`, and both plugin pages.

## Known limitations

- **No in-Jellyfin playback integration.** Stream links open external watch/download URLs in a new browser tab; the plugin does not implement a Jellyfin media source provider or in-player streaming.
- **Endpoints are anonymous.** No `[Authorize]` attributes are applied to the plugin API in this release. Anyone who can reach the Jellyfin server can read/save plugin configuration and call the source endpoints. This is a security TODO for a future pass (add authorization policies and update the plugin pages to send the modern `Authorization: MediaBrowser Token="..."` header).
- **Real content adapters are limited.** Only **Internet Archive** (`archive`) and **Wikimedia Commons** (`wikimedia`) return real items via their public APIs. FAST/streaming sites (Tubi, Pluto, Plex, Hoopla, Kanopy, etc.) and other classics sites are **directory-only**: they render as external site cards and are never scraped. The Library of Congress API was not enabled as an adapter because its endpoint is Cloudflare-challenged for server-side requests; it is directory-only for now.
- **Search and Featured only query adapter sources.** Search is bounded to ~25 seconds overall and 8 concurrent sources; partial results are flagged in the UI.
- **Default sources are a curated subset.** 20 legal/archive-oriented sources are enabled by default, including the Internet Archive and Wikimedia Commons adapters.
- Generic HTML scraping has been removed; there are no synthetic `<source>/watch/<movieId>` URLs or fake movie cards for directory-only sites.

## Credits

- [FMHY](https://fmhy.net) for the source directory
- [Jellyfin](https://jellyfin.org) for the media server

## License

MIT — see [LICENSE](LICENSE).
