#!/usr/bin/env bash
# Smoke test for the FMHY plugin running on Jellyfin 12.4.
# Usage: ./tests/smoke.sh [base-url]   (default: http://127.0.0.1:8096)
#
# The CinePro mock test starts tests/mock_cinepro.py and expects the Jellyfin
# server to be able to reach MOCK_CINEPRO_BASE_URL (default http://127.0.0.1:3900).
# Set SKIP_CINEPRO_MOCK=1 to skip that part.

set -uo pipefail

BASE_URL="${1:-http://127.0.0.1:8096}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TMP_DIR="${TMPDIR:-/tmp}"
MOCK_PORT="${MOCK_CINEPRO_PORT:-3900}"
MOCK_BIND="${MOCK_CINEPRO_BIND:-127.0.0.1}"
MOCK_BASE_URL="${MOCK_CINEPRO_BASE_URL:-http://127.0.0.1:${MOCK_PORT}}"
FAIL=0
MOCK_PID=""

pass() { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; FAIL=1; }

cleanup() {
    if [ -n "$MOCK_PID" ]; then
        kill "$MOCK_PID" 2>/dev/null || true
        wait "$MOCK_PID" 2>/dev/null || true
    fi
}
trap cleanup EXIT

fetch() {
    local path="$1"
    local out="$2"
    curl -sS --max-time 45 -o "$out" -w '%{http_code}' "${BASE_URL}${path}"
}

post_config() {
    local payload="$1"
    local out="$2"
    curl -sS --max-time 20 -o "$out" -w '%{http_code}' -X POST "${BASE_URL}/FmhyPlugin/Configuration" \
        -H 'Content-Type: application/json' \
        -d "$payload"
}

find_python() {
    if command -v python3 >/dev/null 2>&1; then
        echo python3
    elif command -v python >/dev/null 2>&1; then
        echo python
    else
        echo ""
    fi
}

echo "== Saving current configuration =="
orig_code="$(fetch '/FmhyPlugin/Configuration' "$TMP_DIR/fmhy_orig_config.json")"
if [ "$orig_code" = "200" ]; then
    echo "Saved original configuration"
else
    echo "WARN: could not read original configuration (HTTP $orig_code)"
fi

echo "== Native adapters with CinePro disabled =="
code="$(post_config '{"CineProEnabled":false,"EnabledSources":["archive","wikimedia","nasa"]}' "$TMP_DIR/fmhy_post_disabled.json")"
[ "$code" = "200" ] && pass "Configuration POST (CinePro disabled)" || fail "Configuration POST disabled (HTTP $code)"

code="$(fetch '/FmhyPlugin/Categories' "$TMP_DIR/fmhy_cats.json")"
[ "$code" = "200" ] && grep -q '"Id"' "$TMP_DIR/fmhy_cats.json" && pass "Categories returns 200 JSON" || fail "Categories (HTTP $code)"

code="$(fetch '/FmhyPlugin/Sources' "$TMP_DIR/fmhy_sources.json")"
[ "$code" = "200" ] && pass "Sources returns 200" || fail "Sources (HTTP $code)"

code="$(fetch '/FmhyPlugin/SourceLinks?category=free-ads' "$TMP_DIR/fmhy_links.json")"
[ "$code" = "200" ] && grep -q '"Url"' "$TMP_DIR/fmhy_links.json" && pass "SourceLinks directory returns external links" || fail "SourceLinks (HTTP $code)"

code="$(fetch '/FmhyPlugin/Featured' "$TMP_DIR/fmhy_featured_disabled.json")"
if [ "$code" != "200" ]; then
    fail "Featured (CinePro disabled) HTTP $code"
elif grep -Eqi 'Hoopla logo|Logo loading|Open Menu' "$TMP_DIR/fmhy_featured_disabled.json"; then
    fail "Featured contains site chrome text"
elif ! grep -qi 'archive.org\|Internet Archive\|Wikimedia Commons\|NASA' "$TMP_DIR/fmhy_featured_disabled.json"; then
    fail "Featured has no native adapter results"
elif ! grep -q '"Title"' "$TMP_DIR/fmhy_featured_disabled.json"; then
    fail "Featured has no movie titles"
else
    pass "Featured returns real native adapter titles (CinePro disabled)"
fi

code="$(fetch '/FmhyPlugin/Search?query=chaplin&page=1&pageSize=5' "$TMP_DIR/fmhy_search_native.json")"
if [ "$code" = "200" ] && grep -q '"Movies"' "$TMP_DIR/fmhy_search_native.json"; then
    if grep -Eqi '"sourceid"[[:space:]]*:[[:space:]]*"cinepro"' "$TMP_DIR/fmhy_search_native.json"; then
        fail "CinePro returned results while disabled"
    else
        pass "Native search returns JSON without CinePro"
    fi
else
    fail "Native search (HTTP $code)"
fi

echo "== CinePro mock adapter test =="
PYTHON_BIN="$(find_python)"
if [ -n "${SKIP_CINEPRO_MOCK:-}" ]; then
    echo "SKIP: CinePro mock test disabled by SKIP_CINEPRO_MOCK"
elif [ -z "$PYTHON_BIN" ]; then
    echo "SKIP: python3/python not available for mock CinePro server"
elif [ ! -f "$SCRIPT_DIR/mock_cinepro.py" ]; then
    fail "tests/mock_cinepro.py missing"
else
    "$PYTHON_BIN" "$SCRIPT_DIR/mock_cinepro.py" --host "$MOCK_BIND" --port "$MOCK_PORT" >"$TMP_DIR/fmhy_mock_cinepro.log" 2>&1 &
    MOCK_PID=$!

    mock_ready=0
    for _ in $(seq 1 30); do
        if curl -sS --max-time 2 -o /dev/null "http://${MOCK_BIND}:${MOCK_PORT}/v1" 2>/dev/null; then
            mock_ready=1
            break
        fi
        sleep 0.2
    done

    if [ "$mock_ready" != "1" ]; then
        fail "Mock CinePro did not start on http://${MOCK_BIND}:${MOCK_PORT}"
    else
        mock_payload="{\"CineProEnabled\":true,\"CineProBaseUrl\":\"${MOCK_BASE_URL}\",\"CineProApiKey\":\"\",\"TmdbApiKey\":\"\",\"EnabledSources\":[\"archive\",\"wikimedia\",\"nasa\",\"cinepro\"]}"
        code="$(post_config "$mock_payload" "$TMP_DIR/fmhy_post_cinepro.json")"
        [ "$code" = "200" ] && pass "Configuration POST (CinePro enabled mock)" || fail "Configuration POST CinePro (HTTP $code)"

        code="$(fetch '/FmhyPlugin/Search?query=155&page=1&pageSize=5' "$TMP_DIR/fmhy_search_cinepro.json")"
        if [ "$code" = "200" ] \
            && grep -q '"CinePro: MockProvider' "$TMP_DIR/fmhy_search_cinepro.json" \
            && grep -q '"TMDB #155"' "$TMP_DIR/fmhy_search_cinepro.json"; then
            pass "CinePro mock search returns provider-labeled results"
        else
            fail "CinePro mock search (HTTP $code)"
        fi

        code="$(fetch '/FmhyPlugin/StreamLinks/cinepro/155' "$TMP_DIR/fmhy_links_cinepro.json")"
        if [ "$code" = "200" ] \
            && grep -q '"CinePro: MockProvider' "$TMP_DIR/fmhy_links_cinepro.json" \
            && grep -q 'v1/proxy' "$TMP_DIR/fmhy_links_cinepro.json"; then
            pass "CinePro mock stream links expose provider labels"
        else
            fail "CinePro mock stream links (HTTP $code)"
        fi

        code="$(fetch '/FmhyPlugin/Featured' "$TMP_DIR/fmhy_featured_cinepro.json")"
        if [ "$code" = "200" ] \
            && grep -qi 'Internet Archive\|Wikimedia Commons\|NASA' "$TMP_DIR/fmhy_featured_cinepro.json" \
            && grep -q 'CinePro: MockProvider' "$TMP_DIR/fmhy_featured_cinepro.json"; then
            pass "Featured merges native adapters + CinePro mock"
        else
            fail "Featured merged results (HTTP $code)"
        fi
    fi
fi

echo "== Restoring original configuration =="
if [ "$orig_code" = "200" ] && [ -s "$TMP_DIR/fmhy_orig_config.json" ]; then
    code="$(curl -sS --max-time 20 -o "$TMP_DIR/fmhy_restore.json" -w '%{http_code}' -X POST \
        "${BASE_URL}/FmhyPlugin/Configuration" -H 'Content-Type: application/json' \
        --data-binary "@$TMP_DIR/fmhy_orig_config.json")"
    [ "$code" = "200" ] && pass "Original configuration restored" || fail "Restore configuration (HTTP $code)"
fi

code="$(fetch '/web/ConfigurationPage?name=fmhy_configuration' "$TMP_DIR/fmhy_cfg.html")"
[ "$code" = "200" ] && pass "Configuration page loads" || fail "Configuration page (HTTP $code)"

code="$(fetch '/web/ConfigurationPage?name=fmhy_browse' "$TMP_DIR/fmhy_browse.html")"
[ "$code" = "200" ] && pass "Browse page loads" || fail "Browse page (HTTP $code)"

exit "$FAIL"
