# Sourced by the tests, which run with "set -e" in the folder tests/scripts.

SCRIPTS_DIR=$(pwd)
REPO_DIR=$(cd ../.. && pwd)

fail() {
    echo "$1" >&2
    exit 1
}

assert_equal() {
    [ "$1" = "$2" ] || fail "$3: expected '$1' but got '$2'"
}

assert_contains() {
    [[ "$1" == *"$2"* ]] || fail "Expected '$2' in: $1"
}

create_temp_dir() {
    TEST_DIR=$(mktemp -d)
    trap 'rm -rf "${TEST_DIR:?}"' EXIT
}

# Leaves git with no settings from the machine and none inherited from a git hook that runs the tests.
isolate_git() {
    unset $(git rev-parse --local-env-vars)
    export HOME="$TEST_DIR"
    export GIT_CONFIG_NOSYSTEM=1
    export GIT_CONFIG_GLOBAL="$TEST_DIR/gitconfig"
    git config --global user.name "Shell tests"
    git config --global user.email "shell-tests@example.invalid"
    git config --global init.defaultBranch main
}

install_stubs() {
    export STUB_STATE="$TEST_DIR/stub-state"
    STUB_BIN="$TEST_DIR/bin"
    mkdir "$STUB_STATE" "$STUB_BIN"
    cp "$SCRIPTS_DIR/stubs/record.sh" "$STUB_STATE/record.sh"

    local name
    for name in "$@"; do
        cp "$SCRIPTS_DIR/stubs/$name.sh" "$STUB_BIN/$name"
        chmod +x "$STUB_BIN/$name"
    done
    export PATH="$STUB_BIN:$PATH"
}

stub_calls() {
    grep -E "^$1( |\$)" "$STUB_STATE/calls" || true
}

forget_stub_calls() {
    : > "$STUB_STATE/calls"
}

# Takes the command out of reach, also where the machine has it installed.
uninstall_command() {
    local tools="$TEST_DIR/tools"
    mkdir "$tools"
    find /usr/bin -mindepth 1 -maxdepth 1 ! -name "$1" -exec ln -s -t "$tools" {} +
    mv "$STUB_BIN/$1" "$TEST_DIR/uninstalled-$1"
    export PATH="$STUB_BIN:$tools"
    ! command -v "$1" > /dev/null || fail "$1 can still be found"
}
