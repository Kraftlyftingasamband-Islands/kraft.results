#!/bin/bash
# Runs every test_* function in the *.test.sh files beside this script, each in its own bash process.
set -u

cd "$(dirname "$0")" || exit 1

passed=0
failed=0

report_failure() {
    echo "FAIL $1"
    sed 's/^/     /' <<< "$2"
    failed=$((failed + 1))
}

for file in *.test.sh; do
    [ -e "$file" ] || continue

    if ! tests=$(bash -c '. "./$1" && compgen -A function test_' _ "$file" 2>&1); then
        report_failure "$file" "No tests could be loaded. $tests"
        continue
    fi

    for test in $tests; do
        if output=$(bash -c 'set -e; . "./$1"; "$2"' _ "$file" "$test" 2>&1 < /dev/null); then
            echo "PASS $file $test"
            passed=$((passed + 1))
        else
            report_failure "$file $test" "$output"
        fi
    done
done

echo "$passed passed, $failed failed"

if [ $((passed + failed)) -eq 0 ]; then
    echo "No tests found" >&2
    exit 1
fi

[ "$failed" -eq 0 ]
