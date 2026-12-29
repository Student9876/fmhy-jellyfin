#!/usr/bin/env python3
"""Minimal OMSS v1 mock server for testing the plugin's CinePro adapter.

Usage: python3 tests/mock_cinepro.py [--port 3900] [--host 127.0.0.1]
"""
import argparse
import json
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


def sources_for(tmdb_id: str):
    return {
        "id": f"mock-response-{tmdb_id}",
        "expiresAt": "2030-01-01T00:00:00Z",
        "sources": [
            {
                "url": f"/v1/proxy?data=mock-{tmdb_id}-1080p",
                "type": "hls",
                "quality": "1080p",
                "audioTracks": [{"language": "en", "label": "English"}],
                "provider": {"id": "mock", "name": "MockProvider"},
            },
            {
                "url": f"/v1/proxy?data=mock-{tmdb_id}-720p",
                "type": "mp4",
                "quality": "720p",
                "audioTracks": [{"language": "en", "label": "English"}],
                "provider": {"id": "mock2", "name": "MockProvider2"},
            },
        ],
        "subtitles": [],
        "diagnostics": [],
    }


class Handler(BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        # Keep output concise for background test runs.
        print("mock-cinepro:", fmt % args, flush=True)

    def send_json(self, status, payload):
        body = json.dumps(payload).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        path = self.path.split("?", 1)[0].rstrip("/") or "/"
        if path in ("/", "/v1"):
            self.send_json(
                200,
                {
                    "name": "Mock CinePro",
                    "version": "1.0.0",
                    "status": "operational",
                    "spec": "omss",
                    "endpoints": {
                        "movie": "/v1/movies/{id}",
                        "tv": "/v1/tv/{id}/seasons/{s}/episodes/{e}",
                        "proxy": "/v1/proxy?data={encoded_data}",
                    },
                    "media": {"movies": [155, 550]},
                    "providers": [
                        {"id": "mock", "name": "MockProvider", "capabilities": ["movies"]},
                        {"id": "mock2", "name": "MockProvider2", "capabilities": ["movies"]},
                    ],
                },
            )
            return

        if path.startswith("/v1/movies/"):
            tmdb_id = path.rsplit("/", 1)[-1]
            if tmdb_id.isdigit():
                self.send_json(200, sources_for(tmdb_id))
                return

        self.send_json(
            404,
            {
                "error": {"code": "NO_SOURCES_AVAILABLE", "message": f"No mock sources for {path}"},
                "traceId": "00000000-0000-0000-0000-000000000000",
            },
        )


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=3900)
    args = parser.parse_args()
    server = ThreadingHTTPServer((args.host, args.port), Handler)
    print(f"Mock CinePro listening on http://{args.host}:{args.port}", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
