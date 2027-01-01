. ./helpers.sh

# Runs a copy of run.sh beside a test file with the given content. Sets OUTPUT and STATUS.
run_suite() {
    create_temp_dir
    cp run.sh "$TEST_DIR/run.sh"
    if [ -n "$1" ]; then
        echo "$1" > "$TEST_DIR/sample.test.sh"
    fi
    STATUS=0
    OUTPUT=$(bash "$TEST_DIR/run.sh" 2>&1) || STATUS=$?
}

test_passing_tests_are_listed_and_the_run_succeeds() {
    run_suite 'test_one() { true; }; test_two() { true; }'

    assert_equal 0 "$STATUS" "Exit status"
    assert_contains "$OUTPUT" "PASS sample.test.sh test_one"
    assert_contains "$OUTPUT" "PASS sample.test.sh test_two"
}

test_a_failing_command_fails_the_test_and_the_run() {
    run_suite 'test_bad() { echo "the reason"; false; true; }; test_good() { true; }'

    assert_equal 1 "$STATUS" "Exit status"
    assert_contains "$OUTPUT" "FAIL sample.test.sh test_bad"
    assert_contains "$OUTPUT" "the reason"
    assert_contains "$OUTPUT" "PASS sample.test.sh test_good"
}

test_a_run_without_test_files_fails() {
    run_suite ''

    assert_equal 1 "$STATUS" "Exit status"
    assert_contains "$OUTPUT" "No tests found"
}

test_a_file_without_tests_fails_the_run() {
    run_suite 'echo "nothing here"'

    assert_equal 1 "$STATUS" "Exit status"
    assert_contains "$OUTPUT" "FAIL sample.test.sh"
}
