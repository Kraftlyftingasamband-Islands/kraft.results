. ./helpers.sh

# The answers in check-runs/ come from GitHub's list of check runs for python/cpython, captured on 2026-12-31 with
# app_id=15368&filter=latest and cut down to one run and its main fields. success, failure and in-progress are from
# commit 4c732c66941a48d99a73108d24bb7af1868d2a90 and cancelled from 75ff631951f679ce9fc7d3f3a0cfa546a62a1de3.
# failure-and-success joins two of them. none is the answer for actions/checkout with a check_name no check has.

# The deployed checkout is $HOST, and new commits reach its origin through $AUTHOR.
set_up_deployed_host() {
    create_temp_dir
    isolate_git
    install_stubs docker docker-compose curl df sleep
    export KRAFT_DEPLOY_LOCKED=1

    HOST="$TEST_DIR/host"
    AUTHOR="$TEST_DIR/author"
    git init -q --bare "$TEST_DIR/origin.git"
    git init -q "$AUTHOR"
    git -C "$AUTHOR" remote add origin "$TEST_DIR/origin.git"
    cp "$REPO_DIR/deploy.sh" "$AUTHOR/deploy.sh"
    chmod +x "$AUTHOR/deploy.sh"
    push_commit first
    git clone -q "$TEST_DIR/origin.git" "$HOST"

    run_deploy --build
    DEPLOYED_SHA=$(git -C "$HOST" rev-parse HEAD)
    assert_equal "$DEPLOYED_SHA" "$(deployed_commit)" "Commit deployed by the setup"
    forget_stub_calls
}

# Sets PUSHED_SHA.
push_commit() {
    echo "$1" > "$AUTHOR/version"
    git -C "$AUTHOR" add -A
    git -C "$AUTHOR" commit -q -m "$1"
    git -C "$AUTHOR" push -q origin main
    PUSHED_SHA=$(git -C "$AUTHOR" rev-parse HEAD)
}

answer_build_check() {
    cp "$SCRIPTS_DIR/check-runs/$2.json" "$STUB_STATE/check-runs-$1"
}

fail_build_check() {
    echo "$1" > "$STUB_STATE/curl-failure"
}

# Sets STDOUT and STDERR. The script must exit 0.
run_deploy() {
    local status=0
    "$HOST/deploy.sh" "$@" > "$TEST_DIR/stdout" 2> "$TEST_DIR/stderr" || status=$?
    STDOUT=$(cat "$TEST_DIR/stdout")
    STDERR=$(cat "$TEST_DIR/stderr")
    assert_equal 0 "$status" "Exit status of deploy.sh with output '$STDOUT $STDERR'"
}

deployed_commit() {
    cat "$HOST/.last-deployed-commit"
}

assert_deployed() {
    assert_equal "$1" "$(git -C "$HOST" rev-parse HEAD)" "Commit checked out"
    assert_equal "$1" "$(deployed_commit)" "Last deployed commit"
    assert_equal "docker-compose up -d api web" "$(stub_calls docker-compose | grep ' up ')" "Containers started"
}

assert_nothing_deployed() {
    assert_equal "$DEPLOYED_SHA" "$(git -C "$HOST" rev-parse HEAD)" "Commit checked out"
    assert_equal "$DEPLOYED_SHA" "$(deployed_commit)" "Last deployed commit"
    assert_equal "docker-compose version" "$(stub_calls docker-compose)" "Compose calls"
    [ -e "$HOST/untracked" ] || fail "The checkout was cleaned"
}

assert_github_not_asked() {
    assert_equal "" "$(stub_calls curl)" "Calls to GitHub"
}

# One dated line on standard output, which names the manual override.
assert_held_back() {
    assert_nothing_deployed
    assert_equal 1 "$(wc -l < "$TEST_DIR/stdout")" "Lines printed"
    [[ "$STDOUT" =~ [0-9]{2}:[0-9]{2}:[0-9]{2}.*:\  ]] || fail "Expected a dated line: $STDOUT"
    assert_contains "$STDOUT" "$1"
    assert_contains "$STDOUT" "deploy.sh --build"
}

hold_back_for_answer() {
    set_up_deployed_host
    touch "$HOST/untracked"
    push_commit second
    answer_build_check "$PUSHED_SHA" "$1"

    run_deploy

    assert_held_back "Commit $PUSHED_SHA has no successful build check"
}

test_commit_with_successful_check_is_deployed() {
    set_up_deployed_host
    push_commit second
    answer_build_check "$PUSHED_SHA" success

    run_deploy

    assert_deployed "$PUSHED_SHA"
    assert_contains "$STDOUT" "Deploy complete"
}

test_github_is_asked_once_for_the_build_checks_of_the_commit() {
    set_up_deployed_host
    push_commit second
    answer_build_check "$PUSHED_SHA" success

    run_deploy

    local url="https://api.github.com/repos/Kraftlyftingasamband-Islands/kraft.results/commits/$PUSHED_SHA/check-runs"
    assert_equal "curl -fsSL --max-time 20 $url?check_name=build&app_id=15368&filter=latest" "$(stub_calls curl)" \
        "Calls to GitHub"
}

test_commit_without_check_is_held_back() {
    hold_back_for_answer none
}

test_commit_with_running_check_is_held_back() {
    hold_back_for_answer in-progress
}

test_commit_with_failed_check_is_held_back() {
    hold_back_for_answer failure
}

test_commit_with_cancelled_check_is_held_back() {
    hold_back_for_answer cancelled
}

test_commit_with_failed_and_successful_check_is_deployed() {
    set_up_deployed_host
    push_commit second
    answer_build_check "$PUSHED_SHA" failure-and-success

    run_deploy

    assert_deployed "$PUSHED_SHA"
}

test_held_back_commit_is_deployed_when_its_check_succeeds_later() {
    hold_back_for_answer failure
    forget_stub_calls
    answer_build_check "$PUSHED_SHA" success

    run_deploy

    assert_deployed "$PUSHED_SHA"
}

test_refused_call_holds_the_commit_back() {
    set_up_deployed_host
    touch "$HOST/untracked"
    push_commit second
    fail_build_check "22 curl: (22) The requested URL returned error: 422"

    run_deploy

    assert_held_back "The build check of commit $PUSHED_SHA could not be read"
    assert_contains "$STDERR" "The requested URL returned error: 422"
}

test_answer_cut_off_after_a_successful_check_holds_the_commit_back() {
    set_up_deployed_host
    touch "$HOST/untracked"
    push_commit second
    answer_build_check "$PUSHED_SHA" success
    fail_build_check "28 the answer took too long"

    run_deploy

    assert_held_back "The build check of commit $PUSHED_SHA could not be read"
}

test_missing_curl_holds_the_commit_back() {
    set_up_deployed_host
    touch "$HOST/untracked"
    push_commit second
    uninstall_command curl

    run_deploy

    assert_held_back "The build check of commit $PUSHED_SHA could not be read"
    [[ "$STDERR" != *curl* ]] || fail "Expected only the script's own line about curl: $STDERR"
}

test_older_successful_commit_is_not_deployed_when_the_newest_failed() {
    set_up_deployed_host
    touch "$HOST/untracked"
    push_commit second
    answer_build_check "$PUSHED_SHA" success
    push_commit third
    answer_build_check "$PUSHED_SHA" failure

    run_deploy

    assert_held_back "Commit $PUSHED_SHA has no successful build check"
}

test_checked_commit_is_deployed_when_the_branch_moves_during_the_check() {
    set_up_deployed_host
    push_commit second
    local checked_sha=$PUSHED_SHA
    answer_build_check "$checked_sha" success
    cat > "$STUB_STATE/during-curl" <<HOOK
echo third > "$AUTHOR/version"
git -C "$AUTHOR" commit -q -a -m third
git -C "$AUTHOR" push -q origin main
git -C "$HOST" fetch -q origin main
HOOK

    run_deploy

    assert_equal "third" "$(git -C "$HOST" show origin/main:version)" "Branch after the check"
    assert_deployed "$checked_sha"
}

test_commit_is_checked_when_no_deploy_is_recorded() {
    set_up_deployed_host
    rm "$HOST/.last-deployed-commit"
    push_commit second
    answer_build_check "$PUSHED_SHA" failure

    run_deploy

    assert_contains "$STDOUT" "no successful build check"
    [ ! -e "$HOST/.last-deployed-commit" ] || fail "A deploy was recorded"
}

test_github_is_not_asked_while_a_platform_is_running() {
    set_up_deployed_host
    touch "$HOST/untracked" "$STUB_STATE/platform-running"
    push_commit second
    answer_build_check "$PUSHED_SHA" success

    run_deploy

    assert_held_back "A platform is running at a meet"
    assert_github_not_asked
}

test_github_is_not_asked_when_nothing_is_new() {
    set_up_deployed_host
    touch "$HOST/untracked"

    run_deploy

    assert_nothing_deployed
    assert_github_not_asked
}

test_build_option_deploys_the_checkout_without_asking_github() {
    set_up_deployed_host
    push_commit second
    git -C "$HOST" fetch -q origin main
    git -C "$HOST" reset -q --hard origin/main

    run_deploy --build

    assert_deployed "$PUSHED_SHA"
    assert_github_not_asked
}
