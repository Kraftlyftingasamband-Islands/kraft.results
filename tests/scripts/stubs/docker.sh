#!/bin/bash
. "$STUB_STATE/record.sh"

case "$1" in
    info) echo "/var/lib/docker" ;;
    inspect) echo "healthy" ;;
    exec) [ -e "$STUB_STATE/platform-running" ] ;;
    builder | image) ;;
    *)
        echo "docker stub: unexpected call: $*" >&2
        exit 64
        ;;
esac
