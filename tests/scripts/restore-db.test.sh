#!/bin/bash
. ./helpers.sh

set_up_restore() {
    create_temp_dir
    install_stubs docker dotnet ssh
    export TMPDIR="$TEST_DIR"
    unset KRAFT_DOCKER_HOST DOCKER_HOST
    DUMP="$TEST_DIR/dump.bak"
    echo "backup" > "$DUMP"
}

use_context() {
    export KRAFT_DOCKER_HOST=
    echo "$1" > "$STUB_STATE/context-endpoint"
}

# Runs the script on a terminal where the given text is typed. Sets OUTPUT and STATUS.
restore_on_terminal() {
    local command
    command=$(printf '%q ' "$REPO_DIR/restore-db.sh" "$DUMP")
    STATUS=0
    OUTPUT=$(set -o pipefail; printf '%s' "$1" | SHELL=/bin/bash timeout 30 script -qec "$command" /dev/null | tr -d '\r') || STATUS=$?
}

# Runs the script with a file as standard input. Sets OUTPUT, STATUS and UNREAD.
restore_without_terminal() {
    printf 'kraft-db\n' > "$TEST_DIR/input"
    STATUS=0
    {
        "$REPO_DIR/restore-db.sh" "$DUMP" > "$TEST_DIR/output" 2>&1 || STATUS=$?
        UNREAD=$(cat)
    } < "$TEST_DIR/input"
    OUTPUT=$(cat "$TEST_DIR/output")
}

assert_restored() {
    assert_equal 0 "$STATUS" "Exit status with output '$OUTPUT'"
    assert_contains "$OUTPUT" "Database 'kraft-db' restored"
    assert_equal "docker restart kraft-api" "$(stub_calls 'docker restart')" "Restarted containers"
}

assert_refused() {
    assert_equal 1 "$STATUS" "Exit status with output '$OUTPUT'"
    assert_contains "$OUTPUT" "Nothing was changed"
    assert_equal "" "$(stub_calls '(docker (exec|restart)|dotnet|ssh)')" "Calls that change something"
}

assert_not_asked() {
    [[ "$OUTPUT" != *"database name"* && "$OUTPUT" != *"is lost"* ]] || fail "The script asked: $OUTPUT"
}

test_the_database_name_restores_on_a_remote_host() {
    set_up_restore

    restore_on_terminal $'kraft-db\n'

    assert_restored
    assert_contains "$(stub_calls ssh)" "-L"
}

test_the_warning_names_what_is_replaced_before_the_question() {
    set_up_restore

    restore_on_terminal $'no\n'

    local warning="${OUTPUT%%Type the database name*}"
    assert_contains "$OUTPUT" "Type the database name"
    assert_contains "$warning" "database 'kraft-db' in container 'kraft-sql' on ssh://tower"
    assert_contains "$warning" "$DUMP"
    assert_contains "$warning" "Everything entered since the dump was made is lost"
}

test_a_wrong_name_is_refused() {
    set_up_restore

    restore_on_terminal $'kraft\n'

    assert_refused
}

test_a_name_in_another_case_is_refused() {
    set_up_restore

    restore_on_terminal $'KRAFT-DB\n'

    assert_refused
}

test_a_name_with_surrounding_spaces_is_refused() {
    set_up_restore

    restore_on_terminal $' kraft-db \n'

    assert_refused
}

test_an_empty_line_is_refused() {
    set_up_restore

    restore_on_terminal $'\n'

    assert_refused
}

test_end_of_input_is_refused() {
    set_up_restore

    restore_on_terminal ''

    assert_refused
}

test_without_a_terminal_a_remote_target_is_refused_and_the_input_is_not_read() {
    set_up_restore

    restore_without_terminal

    assert_refused
    assert_contains "$OUTPUT" "Everything entered since the dump was made is lost"
    assert_contains "$OUTPUT" "needs a terminal"
    assert_equal "kraft-db" "$UNREAD" "Input left unread"
}

test_the_local_daemon_is_not_asked_about_on_a_terminal() {
    set_up_restore
    export KRAFT_DOCKER_HOST=

    restore_on_terminal ''

    assert_restored
    assert_not_asked
    assert_contains "$OUTPUT" "Target Docker host: local"
}

test_the_local_daemon_is_not_asked_about_without_a_terminal() {
    set_up_restore
    export KRAFT_DOCKER_HOST=

    restore_without_terminal

    assert_restored
    assert_not_asked
}

test_a_named_pipe_is_local() {
    set_up_restore
    use_context 'npipe:////./pipe/docker_engine'

    restore_without_terminal

    assert_restored
    assert_not_asked
}

test_tcp_to_localhost_is_remote() {
    set_up_restore
    export KRAFT_DOCKER_HOST=tcp://localhost:2375

    restore_without_terminal

    assert_refused
    assert_contains "$OUTPUT" "on tcp://localhost:2375"
}

test_a_remote_context_with_an_empty_docker_host_is_remote() {
    set_up_restore
    use_context 'ssh://elsewhere'

    restore_without_terminal

    assert_refused
    assert_contains "$OUTPUT" "Target Docker host: ssh://elsewhere"
    assert_contains "$OUTPUT" "on ssh://elsewhere"
}

test_a_restore_to_a_remote_context_does_not_report_local() {
    set_up_restore
    use_context 'tcp://elsewhere:2375'

    restore_on_terminal $'kraft-db\n'

    assert_restored
    assert_contains "$OUTPUT" "migrations applied on tcp://elsewhere:2375."
}

test_an_endpoint_that_cannot_be_read_is_remote() {
    set_up_restore
    export KRAFT_DOCKER_HOST=
    touch "$STUB_STATE/context-inspect-failure"

    restore_without_terminal

    assert_refused
    assert_contains "$OUTPUT" "Target Docker host: unknown"
}

test_an_unreadable_endpoint_is_shown_with_docker_host() {
    set_up_restore
    touch "$STUB_STATE/context-inspect-failure"

    restore_without_terminal

    assert_refused
    assert_contains "$OUTPUT" "Target Docker host: unknown (ssh://tower)"
}

test_an_empty_endpoint_is_remote() {
    set_up_restore
    use_context ''

    restore_without_terminal

    assert_refused
    assert_contains "$OUTPUT" "Target Docker host: unknown"
}

test_a_stopped_container_on_a_remote_context_ends_before_the_question() {
    set_up_restore
    use_context 'ssh://elsewhere'
    echo "false" > "$STUB_STATE/running-kraft-sql"

    restore_on_terminal $'kraft-db\n'

    assert_equal 1 "$STATUS" "Exit status with output '$OUTPUT'"
    assert_contains "$OUTPUT" "is not running on ssh://elsewhere (state: false)"
    assert_not_asked
}

test_a_missing_dump_ends_before_the_question() {
    set_up_restore
    rm "$DUMP"

    restore_on_terminal $'kraft-db\n'

    assert_equal 1 "$STATUS" "Exit status with output '$OUTPUT'"
    assert_contains "$OUTPUT" "File not found"
    assert_not_asked
}
