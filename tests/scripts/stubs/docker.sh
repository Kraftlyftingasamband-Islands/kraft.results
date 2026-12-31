#!/bin/bash
. "$STUB_STATE/record.sh"

health() {
    local phase="before-build"
    if grep -q '^docker-compose .*up .*--no-build' "$STUB_STATE/calls"; then
        phase="after-rollback"
    elif grep -q '^docker-compose up ' "$STUB_STATE/calls"; then
        phase="after-deploy"
    fi
    cat "$STUB_STATE/health-$phase" 2>/dev/null || echo "healthy"
}

inspect() {
    local container="${!#}"
    if [ -e "$STUB_STATE/missing-$container" ]; then
        # Docker prints an empty line before the error when a format is given.
        echo
        echo "Error: No such container: $container" >&2
        exit 1
    fi

    case "$*" in
        *.Config.Image*) echo "sha256:running-$container host_${container#kraft-}" ;;
        *) health ;;
    esac
}

case "$1" in
    info) echo "/var/lib/docker" ;;
    inspect) inspect "$@" ;;
    exec) [ -e "$STUB_STATE/platform-running" ] ;;
    tag)
        if [ -e "$STUB_STATE/tag-failure" ] && [ "$3" = "$(cat "$STUB_STATE/tag-failure")" ]; then
            echo "docker stub: tag-failure" >&2
            exit 1
        fi
        ;;
    builder | image) ;;
    *)
        echo "docker stub: unexpected call: $*" >&2
        exit 64
        ;;
esac
