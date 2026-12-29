# FMHY-Indexers v0.4 compatibility assessment

The plugin does not currently execute `FMHY-Indexers` v0.4 JSON files. This was evaluated against the `v0.4/videasy.json` specification in [VOD-Downloaders/FMHY-Indexers](https://github.com/VOD-Downloaders/FMHY-Indexers).

## What the v0.4 JSON contains

Typical fields:

- `name`, optional `algorithm_name`
- `server_list[]`: display `name`, `description`, and a site-specific `search_url` (for example `https://api.speedracelight.com/mb-flix/sources-with-title`)
- `uses_cloudflare`
- `search.emulate_url` / `search.headers` (browser emulation/referer headers)
- `stream.headers`, `download.max_requests`, `download.order`, `download.segment_download` (timeouts/retries/headers), `download.segment_post_download` (front/back byte trimming)

## Why it is not executable as a generic loader

- **No generic request/response contract.** `search_url` is an endpoint for a site-specific backend; each site expects different query parameters/body (title, TMDB id, media type, season/episode), and returns opaque/encrypted payloads. The spec does not define a common search query schema or response schema.
- **Decryption/stream extraction lives in FMHY-Downloader code.** The JSON only carries download tuning and headers; each indexer relies on handwritten per-site algorithm/decryptor logic (sometimes called `algorithm_name`) in the downloader. Without that code, a generic loader cannot turn responses into playable streams.
- **Cloudflare/browser emulation and download internals.** Fields such as `uses_cloudflare`, `emulate_url`, `segment_post_download.remove_front_bytes`, and per-segment retry headers are operational settings for a full downloader, not a self-contained API a Jellyfin plugin can consume.
- **Would reintroduce fake/broken cards.** Executing only the URL without site-specific parsing would return HTML/JS chrome or failures — the exact behavior the adapter-only approach removed.

## Current path for new sources

1. If a site has a clean public/HTTP API, add a dedicated `IMovieSourceAdapter` in `FmhyPlugin/Services/Adapters/` and register it in `PluginServiceRegistrator`.
2. For sites already implemented as CinePro providers, run CinePro externally and enable the `cinepro` adapter; no plugin code changes are needed.
3. Revisit an FMHY-Indexers loader only if a stable, documented algorithm module format (decryption/extraction included) becomes available independently of FMHY-Downloader internals.
