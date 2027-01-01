#!/bin/bash
. "$STUB_STATE/record.sh"

fail_if_set() {
    if [ -e "$STUB_STATE/$1" ]; then
        echo "docker-compose stub: $1" >&2
        exit 1
    fi
}

if [ "$1" = "-f" ]; then
    cp "$2" "$STUB_STATE/rollback-compose-file"
fi

if [[ " $* " == *" up "* ]] && [ -e "$STUB_STATE/during-up" ]; then
    . "$STUB_STATE/during-up"
fi

case " $* " in
    *" build "*) fail_if_set "build-failure" ;;
    *" up "*" --no-build "*) fail_if_set "rollback-up-failure" ;;
    *" up "*) fail_if_set "up-failure" ;;
esac
