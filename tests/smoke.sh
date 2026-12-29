#!/usr/bin/env bash
# Smoke test for the FMHY plugin running on Jellyfin 12.4.
# Usage: ./tests/smoke.sh [base-url]   (default: http://127.0.0.1:8096)

set -uo pipefail

BASE_URL="${1:-http://127.0.0.1:8096}"
TMP_DIR="${TMPDIR:-/tmp}"
FAIL=0

pass() { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; FAIL=1; }

fetch() {
    local path="$1"
    local out="$2"
    curl -sS --max-time 40 -o "$out" -w '%{http_code}' "${BASE_URL}${path}"
}

code="$(fetch '/FmhyPlugin/Categories' "$TMP_DIR/fmhy_cats.json")"
[ "$code" = "200" ] && grep -q '"Id"' "$TMP_DIR/fmhy_cats.json" && pass "Categories returns 200 JSON" || fail "Categories (HTTP $code)"

code="$(fetch '/FmhyPlugin/Sources' "$TMP_DIR/fmhy_sources.json")"
[ "$code" = "200" ] && pass "Sources returns 200" || fail "Sources (HTTP $code)"

code="$(fetch '/FmhyPlugin/SourceLinks?category=free-ads' "$TMP_DIR/fmhy_links.json")"
[ "$code" = "200" ] && grep -q '"Url"' "$TMP_DIR/fmhy_links.json" && pass "SourceLinks directory returns external links" || fail "SourceLinks (HTTP $code)"

code="$(fetch '/FmhyPlugin/Featured' "$TMP_DIR/fmhy_featured.json")"
if [ "$code" != "200" ]; then
    fail "Featured (HTTP $code)"
elif grep -Eqi 'Hoopla logo|Logo loading|Open Menu' "$TMP_DIR/fmhy_featured.json"; then
    fail "Featured contains site chrome text"
elif ! grep -qi 'archive.org\|Internet Archive\|Wikimedia Commons' "$TMP_DIR/fmhy_featured.json"; then
    fail "Featured has no adapter results"
elif ! grep -q '"Title"' "$TMP_DIR/fmhy_featured.json"; then
    fail "Featured has no movie titles"
else
    pass "Featured returns real adapter titles"
fi

code="$(fetch '/FmhyPlugin/Search?query=chaplin&page=1&pageSize=5' "$TMP_DIR/fmhy_search.json")"
if [ "$code" = "200" ] && grep -q '"Movies"' "$TMP_DIR/fmhy_search.json"; then
    pass "Search returns a JSON result envelope"
else
    fail "Search (HTTP $code)"
fi

code="$(fetch '/web/ConfigurationPage?name=fmhy_configuration' "$TMP_DIR/fmhy_cfg.html")"
[ "$code" = "200" ] && pass "Configuration page loads" || fail "Configuration page (HTTP $code)"

code="$(fetch '/web/ConfigurationPage?name=fmhy_browse' "$TMP_DIR/fmhy_browse.html")"
[ "$code" = "200" ] && pass "Browse page loads" || fail "Browse page (HTTP $code)"

exit "$FAIL"
