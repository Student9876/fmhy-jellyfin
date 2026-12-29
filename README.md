# FMHY Free Movies Jellyfin Plugin

A Jellyfin plugin that lists free movie sources curated from [fmhy.net](https://fmhy.net), with an adapter framework for real content sources and an optional [CinePro](https://github.com/cinepro-org/core) / OMSS multi-provider backend.

## Requirements

- **Jellyfin 12.4** (plugin ABI `12.4.0.0`, server and web)
- **.NET 10** (Jellyfin 12 ships the .NET 10 runtime)
- Plugin GUID: `a1b2c3d4-e5f6-7890-abcd-ef1234567890`

This plugin targets Jellyfin 12.4 only. It is not compatible with Jellyfin 10.x or 11.x.

## Adapters and honest coverage

The plugin does **not** claim to scrape all FMHY sources. Only adapter-backed sources return in-app movie cards and stream links:

| Source id | Adapter | Notes |
|---|---|---|
| `archive` | Internet Archive | Advanced search + metadata APIs; details page and direct downloads |
| `wikimedia` | Wikimedia Commons | MediaWiki API video search; file page and direct media links |
| `nasa` | NASA Image and Video Library | Public API (no key); details page and direct MP4 links |
| `cinepro` | CinePro / OMSS (optional, external) | Multi-provider stream resolution by TMDB id; requires a running external CinePro server |

All other FMHY sources (Tubi, Pluto, Plex, Hoopla, Kanopy, PopcornFlix, aggregators, multi-server sites, other classics sites, etc.) are **directory-only**: they appear as external-site cards via `/FmhyPlugin/SourceLinks` and are never scraped. Generic HTML scraping is intentionally not used.

Coverage is therefore a small, verified adapter subset plus whatever providers your own CinePro instance supports. Broader FMHY coverage depends on adding new adapters (or CinePro providers), not on scraping.

## Installation (Termux / Linux)

1. Download or build `FmhyPlugin.zip`.
2. Extract into a **plugin subfolder** under your Jellyfin plugins directory. For Termux:

   ```bash
   PLUGIN_DIR="$HOME/.local/share/jellyfin/plugins/FmhyPlugin"
   mkdir -p "$PLUGIN_DIR"
   # copy the contents of the zip into $PLUGIN_DIR
   chmod -R u+rwX,go+rX "$PLUGIN_DIR"
   ```

   Expected layout:

   ```text
   ~/.local/share/jellyfin/plugins/FmhyPlugin/
   ├── FmhyPlugin.dll
   ├── HtmlAgilityPack.dll
   ├── FmhyPlugin.deps.json
   ├── meta.json
   └── FmhyPlugin.pdb   (optional, not required)
   ```

   Jellyfin only discovers plugin **subdirectories**; do not place the DLLs directly in `~/.local/share/jellyfin/plugins/`.

3. Restart Jellyfin.
4. Confirm **Dashboard → Plugins → FMHY Free Movies** shows **Active**, version `1.0.1.0`.

### Where to find the pages

- Configuration: `/web/ConfigurationPage?name=fmhy_configuration`
- Browse: `/web/ConfigurationPage?name=fmhy_browse`

In Jellyfin 12's React web client, plugin main-menu entries are not a first-class feature; open the pages directly if they do not appear in the navigation menu.

## Configuration

The configuration page lets you:

- Enable/disable individual sources, with **Enable Recommended** using the curated default subset
- Adjust request timeout (3–60s), max results per source, cache duration, user agent, and optional HTTP proxy
- Configure the optional CinePro integration:
  - **Enable CinePro adapter** (`CineProEnabled`)
  - **CinePro base URL** (`CineProBaseUrl`, default `http://127.0.0.1:3000`)
  - **CinePro bearer token** (`CineProApiKey`, optional for an authenticated reverse proxy)
  - **TMDB API key** (`TmdbApiKey`, v3 key or v4 read token)

The OMSS specification resolves streams by TMDB id only and explicitly excludes title search. Therefore CinePro title search uses TMDB's search API when `TmdbApiKey` is set (CinePro itself also needs a TMDB key). A bare numeric query (e.g. `155`) is treated as a direct TMDB id lookup. If CinePro is disabled or unreachable, native adapters (Internet Archive, Wikimedia Commons, NASA) continue to work.

Default enabled sources are a curated subset including the `archive`, `wikimedia`, `nasa` adapters, `cinepro` (gated by `CineProEnabled`), and legal/directory sites.

### API endpoints

| Endpoint | Method | Description |
|---|---|---|
| `/FmhyPlugin/Sources` | GET | All available sources |
| `/FmhyPlugin/Sources/Enabled` | GET | Enabled sources |
| `/FmhyPlugin/Sources/Recommended` | GET | Curated default-enabled source ids |
| `/FmhyPlugin/SourceLinks?category=` | GET | Directory links for enabled non-adapter sources (external sites) |
| `/FmhyPlugin/SourceLinks/{sourceId}` | GET | External link details for one source |
| `/FmhyPlugin/Search?query=&page=&pageSize=` | GET | Concurrent bounded search across enabled adapters (partial results on timeout) |
| `/FmhyPlugin/Featured` | GET | Merged featured items from enabled adapters (native + CinePro if enabled) |
| `/FmhyPlugin/Category/{category}` | GET | Items by category from adapter sources |
| `/FmhyPlugin/Categories` | GET | Available categories |
| `/FmhyPlugin/StreamLinks/{sourceId}/{movieId}` | GET | Real stream links from adapters (with provider labels); external site link for directory sources |
| `/FmhyPlugin/Configuration` | GET/POST | Read/update plugin configuration |

Search results show adapter/provider labels such as `Internet Archive`, `NASA`, or `CinePro: MockProvider`. Stream links include the provider label for CinePro sources.

## Optional CinePro deployment on Termux / OCI ARM

CinePro is an **external service** and is not bundled with this plugin. It requires Node.js 20+, Redis (recommended over memory cache), and a TMDB API key. See the [CinePro documentation](https://docs.cinepro.cc/quickstart) and [core repo](https://github.com/cinepro-org/core).

### Termux

```bash
pkg install nodejs redis
redis-server --daemonize yes

git clone https://github.com/cinepro-org/core.git
cd core
npm install
cp .env.example .env
# Edit .env and set at least:
#   TMDB_API_KEY=your_tmdb_api_key
#   CACHE_TYPE=redis
#   REDIS_HOST=127.0.0.1
#   REDIS_PORT=6379
#   HOST=127.0.0.1
#   PORT=3000
npm run build
nohup node dist/server.js > ~/cinepro.log 2>&1 &

# verify
curl -sS http://127.0.0.1:3000/v1
```

Then in the plugin configuration enable **CinePro adapter**, keep base URL `http://127.0.0.1:3000` (or your LAN/OCI URL), and add your TMDB key for title search/featured. If Jellyfin and CinePro run on the same phone, `127.0.0.1` is the right base URL.

### OCI ARM / Docker

```bash
docker run -d --name cinepro-core -p 3000:3000 \
  -e TMDB_API_KEY=your_tmdb_key \
  -e CACHE_TYPE=redis \
  -e REDIS_HOST=your-redis-host \
  ghcr.io/cinepro-org/core:latest
```

Point `CineProBaseUrl` at that instance. Increase the plugin request timeout to 30–60s if your CinePro providers are slow.

## Building from source

Requires the **.NET 10 SDK**.

### PC / Linux / CI

```bash
dotnet publish FmhyPlugin/FmhyPlugin.csproj -c Release -o dist/FmhyPlugin
cp FmhyPlugin/meta.json dist/FmhyPlugin/meta.json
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

The published folder contains `FmhyPlugin.dll`, `HtmlAgilityPack.dll`, `FmhyPlugin.deps.json`, `meta.json` (and optionally `FmhyPlugin.pdb`), and must not contain `Jellyfin.Controller.dll`, `Jellyfin.Model.dll`, or `Jellyfin.Common.dll`.

## Tests / smoke

```bash
./tests/smoke.sh http://127.0.0.1:8096
```

`tests/smoke.sh`:

- Saves and restores your current plugin configuration.
- Disables CinePro and checks native adapters still work (`Featured` returns real Internet Archive / Wikimedia Commons / NASA titles; no site chrome; search returns native results).
- Starts `tests/mock_cinepro.py` (needs `python3` or `python`) and enables CinePro against it, then checks:
  - search for TMDB `155` returns `CinePro: MockProvider` provider labels
  - `/FmhyPlugin/StreamLinks/cinepro/155` returns CinePro proxy links with provider labels
  - `Featured` merges native adapter titles with CinePro mock results
- Checks the configuration and browse pages load.

The mock CinePro binds to `127.0.0.1:3900` by default, so run the smoke test on the same host as Jellyfin (Termux). Override with `MOCK_CINEPRO_BIND`, `MOCK_CINEPRO_PORT`, or `MOCK_CINEPRO_BASE_URL` if the Jellyfin server reaches the mock via another address. Set `SKIP_CINEPRO_MOCK=1` to skip the mock portion.

## Known limitations

- **No in-Jellyfin playback integration.** Stream links open external watch/download/proxy URLs in a new browser tab; the plugin does not implement a Jellyfin media source provider or in-player streaming.
- **Endpoints are anonymous.** No `[Authorize]` attributes are applied to the plugin API in this release. Anyone who can reach the Jellyfin server can read/save plugin configuration and call the source endpoints, including CinePro proxy links. This is a security TODO for a future pass.
- **Real content adapters are limited** to Internet Archive, Wikimedia Commons, NASA, and optional CinePro. Other sources are directory links only. CinePro's coverage depends on the providers enabled in your CinePro instance and is not guaranteed.
- **CinePro search needs TMDB.** OMSS has no title-search endpoint, so title search/featured uses TMDB when `TmdbApiKey` is set; numeric queries work as direct TMDB ids.
- **Search and Featured only query adapter sources.** Search is bounded to ~25 seconds overall and 8 concurrent sources; partial results are flagged in the UI. CinePro search resolves up to 5 TMDB results per request.
- **FMHY-Indexers v0.4 JSON is not executed.** See [docs/FMHY-Indexers.md](docs/FMHY-Indexers.md) for why it is tied to FMHY-Downloader internals and skipped for now.
- Search result links come from source APIs/CinePro and are not validated for playability. Directory sites may require sign-in, VPN, or ad blockers.

## Credits

- [FMHY](https://fmhy.net) for the source directory
- [Jellyfin](https://jellyfin.org) for the media server
- [CinePro Core](https://github.com/cinepro-org/core) and [OMSS](https://github.com/omss-spec/omss-spec) for the optional external multi-provider backend

## License

MIT — see [LICENSE](LICENSE).
