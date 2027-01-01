#!/bin/bash
. "$STUB_STATE/record.sh"

health() {
    local container=$1
    local phase="before-build"
    if grep -q '^docker-compose .*up .*--no-build' "$STUB_STATE/calls"; then
        phase="after-rollback"
    elif grep -q '^docker-compose up ' "$STUB_STATE/calls"; then
        phase="after-deploy"
    fi
    local answer="health-$phase"
    if [ "$container" != "kraft-api" ]; then
        answer="$answer-$container"
    fi
    cat "$STUB_STATE/$answer" 2>/dev/null || echo "healthy"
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
        *.State.Running*) cat "$STUB_STATE/running-$container" 2>/dev/null || echo "true" ;;
        *.IPAddress*) echo "172.18.0.2 " ;;
        *.Config.Image*) echo "sha256:running-$container host_${container#kraft-}" ;;
        *.State.Health.Log*) cat "$STUB_STATE/health-log-$container" 2>/dev/null || true ;;
        *) health "$container" ;;
    esac
}

context_inspect() {
    if [ -e "$STUB_STATE/context-inspect-failure" ]; then
        echo "docker stub: context-inspect-failure" >&2
        exit 1
    fi
    # As with Docker, DOCKER_HOST wins over the current context.
    if [ -n "${DOCKER_HOST:-}" ]; then
        echo "$DOCKER_HOST"
    else
        cat "$STUB_STATE/context-endpoint" 2>/dev/null || echo "unix:///var/run/docker.sock"
    fi
}

sql_container_exec() {
    case "$*" in
        "exec -i "*) cat > /dev/null ;;
        *" printenv "*) echo "stub-password" ;;
    esac
}

case "$1" in
    context) context_inspect ;;
    port) echo "0.0.0.0:14330" ;;
    restart) ;;
    info) echo "/var/lib/docker" ;;
    inspect) inspect "$@" ;;
    exec)
        case "$*" in
            "exec kraft-sql "* | "exec -i kraft-sql "*) sql_container_exec "$@" ;;
            *) [ -e "$STUB_STATE/platform-running" ] ;;
        esac
        ;;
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
