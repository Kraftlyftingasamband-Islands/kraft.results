#!/bin/bash
. "$STUB_STATE/record.sh"

if [ -e "$STUB_STATE/during-curl" ]; then
    . "$STUB_STATE/during-curl"
fi

sha=$(sed -E 's|.*/commits/([^/]+)/check-runs.*|\1|' <<< "$*")
if [ -e "$STUB_STATE/check-runs-$sha" ]; then
    cat "$STUB_STATE/check-runs-$sha"
fi

if [ -e "$STUB_STATE/curl-failure" ]; then
    read -r status message < "$STUB_STATE/curl-failure"
    echo "$message" >&2
    exit "$status"
fi

if [ ! -e "$STUB_STATE/check-runs-$sha" ]; then
    echo "curl stub: no answer set for: $*" >&2
    exit 64
fi
