. ./helpers.sh

# The answers in check-runs/ come from GitHub's list of check runs for python/cpython, captured on 2026-12-31 with
# app_id=15368&filter=latest and cut down to one run and its main fields. success, failure and in-progress are from
# commit 4c732c66941a48d99a73108d24bb7af1868d2a90 and cancelled from 75ff631951f679ce9fc7d3f3a0cfa546a62a1de3.
# failure-and-success joins two of them. none is the answer for actions/checkout with a check_name no check has.

MIGRATIONS="src/KRAFT.Results.WebApi/Migrations"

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
    echo "compose file of first" > "$AUTHOR/docker-compose.yml"
    mkdir -p "$AUTHOR/$MIGRATIONS"
    echo "first migration" > "$AUTHOR/$MIGRATIONS/First.cs"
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

# Sets STDOUT and STDERR. The script must exit with the status given first.
run_deploy_expecting() {
    local expected=$1
    local status=0
    shift
    "$HOST/deploy.sh" "$@" > "$TEST_DIR/stdout" 2> "$TEST_DIR/stderr" || status=$?
    STDOUT=$(cat "$TEST_DIR/stdout")
    STDERR=$(cat "$TEST_DIR/stderr")
    assert_equal "$expected" "$status" "Exit status of deploy.sh with output '$STDOUT $STDERR'"
}

run_deploy() {
    run_deploy_expecting 0 "$@"
}

run_failing_deploy() {
    run_deploy_expecting 1 "$@"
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

# Pushes a commit whose build check succeeded, with a compose file of its own.
push_deployable_commit() {
    echo "compose file of $1" > "$AUTHOR/docker-compose.yml"
    push_commit "$1"
    answer_build_check "$PUSHED_SHA" success
}

answer_health() {
    echo "$2" > "$STUB_STATE/health-$1"
}

# Answers the health of kraft-web, as Docker prints it: the health status, or the container's status when it has no
# health check.
answer_web_health() {
    echo "$2" > "$STUB_STATE/health-$1-kraft-web"
}

# Changes the answers when the poll with the given number starts to wait.
run_during_poll() {
    cat > "$STUB_STATE/during-sleep" <<HOOK
if [ "\$(grep -c '^sleep ' "$STUB_STATE/calls")" -eq $1 ]; then
    $2
fi
HOOK
}

# Leaves the host on the first commit with the second one, PUSHED_SHA, marked as failed.
set_up_rolled_back_host() {
    set_up_deployed_host
    push_deployable_commit second
    answer_health after-deploy unhealthy
    run_failing_deploy
    assert_equal "$PUSHED_SHA" "$(failed_commit)" "Commit marked as failed by the setup"
    rm "$STUB_STATE/health-after-deploy"
    forget_stub_calls
}

failed_commit() {
    cat "$HOST/.failed-commit"
}

compose_changes() {
    stub_calls docker-compose | grep -v ' version$' || true
}

ROLLBACK_UP="docker-compose -f .rollback-compose.yml --project-directory . up -d --no-build api web"

# The images are tagged before the build and tagged back before the previous version starts.
assert_previous_version_started() {
    local expected="docker tag sha256:running-kraft-api kraft-api:previous
docker tag sha256:running-kraft-web kraft-web:previous
docker-compose build api
docker-compose build web
docker-compose up -d api web
docker tag kraft-api:previous host_api
docker tag kraft-web:previous host_web
$ROLLBACK_UP"
    assert_equal "$expected" "$(grep -E '^docker tag |^docker-compose .*(build|up) ' "$STUB_STATE/calls")" \
        "Images and containers changed"
    assert_equal "compose file of first" "$(cat "$STUB_STATE/rollback-compose-file")" "Compose file of the rollback"
}

assert_rolled_back() {
    assert_previous_version_started
    assert_equal "$DEPLOYED_SHA" "$(deployed_commit)" "Last deployed commit"
    assert_equal "$PUSHED_SHA" "$(failed_commit)" "Failed commit"
    assert_contains "$STDERR" "Commit $PUSHED_SHA failed, commit $DEPLOYED_SHA is running again"
    assert_no_rollback_file_left
}

assert_rollback_failed() {
    assert_contains "$STDERR" "Rollback failed"
    [[ "$STDERR" != *"is running again"* ]] || fail "The rollback was reported as done: $STDERR"
    assert_equal "$DEPLOYED_SHA" "$(deployed_commit)" "Last deployed commit"
    assert_not_marked_as_failed
    assert_no_rollback_file_left
}

assert_no_rollback_file_left() {
    [ ! -e "$HOST/.rollback-compose.yml" ] || fail "The temporary compose file was left behind"
}

assert_not_marked_as_failed() {
    [ ! -e "$HOST/.failed-commit" ] || fail "The commit was marked as failed"
}

# Expects the given reasons and no others.
assert_not_rolled_back() {
    local expected
    expected=$(printf '%s\n' "$@")
    assert_equal "$expected" "$(sed -n 's/^No rollback: //p' "$TEST_DIR/stderr")" "Reasons for no rollback"
    assert_equal "docker-compose up -d api web" "$(compose_changes | grep ' up ')" "Containers started"
    assert_equal "$DEPLOYED_SHA" "$(deployed_commit)" "Last deployed commit"
    assert_not_marked_as_failed
}

run_unhealthy_deploy() {
    answer_health after-deploy unhealthy
    run_failing_deploy "$@"
}

test_unhealthy_deploy_starts_the_previous_images_with_their_compose_file() {
    set_up_deployed_host
    push_deployable_commit second

    run_unhealthy_deploy

    assert_rolled_back
    assert_contains "$STDERR" "Deploy failed, kraft-api is unhealthy after 5 minutes"
    assert_equal 60 "$(stub_calls sleep | wc -l)" "Polls before the rollback"
}

# Prints the lines about containers that are not healthy, without the date.
failures_printed() {
    grep -E ' failed, kraft-|^Last health check: ' "$TEST_DIR/stderr" | sed 's/^.*: \(Deploy\|Rollback\) failed/\1 failed/'
}

test_deploy_is_recorded_once_both_containers_are_healthy() {
    set_up_deployed_host
    push_deployable_commit second
    answer_health after-deploy starting
    answer_web_health after-deploy starting
    run_during_poll 20 "echo healthy > '$STUB_STATE/health-after-deploy'"
    cat >> "$STUB_STATE/during-sleep" <<HOOK
if [ "\$(grep -c '^sleep ' "$STUB_STATE/calls")" -eq 60 ]; then
    echo healthy > "$STUB_STATE/health-after-deploy-kraft-web"
fi
HOOK

    run_deploy

    assert_deployed "$PUSHED_SHA"
    assert_equal 60 "$(stub_calls sleep | wc -l)" "Polls until both were healthy"
}

test_unhealthy_web_starts_the_previous_version() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health after-deploy unhealthy
    echo "older web probe
newest web probe" > "$STUB_STATE/health-log-kraft-web"
    echo "api probe" > "$STUB_STATE/health-log-kraft-api"

    run_failing_deploy

    assert_rolled_back
    assert_equal "Deploy failed, kraft-web is unhealthy after 5 minutes
Last health check: newest web probe" "$(failures_printed)" "Failures printed"
}

test_both_containers_share_one_time_limit() {
    set_up_deployed_host
    push_deployable_commit second
    answer_health after-deploy starting
    answer_web_health after-deploy unhealthy
    run_during_poll 40 "echo healthy > '$STUB_STATE/health-after-deploy'"

    run_failing_deploy

    assert_rolled_back
    assert_equal 60 "$(stub_calls sleep | wc -l)" "Polls before the rollback"
}

test_every_unhealthy_container_is_named_with_its_last_health_check() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health after-deploy starting
    echo "api probe" > "$STUB_STATE/health-log-kraft-api"
    echo "web probe" > "$STUB_STATE/health-log-kraft-web"

    run_unhealthy_deploy

    assert_rolled_back
    assert_equal "Deploy failed, kraft-api is unhealthy after 5 minutes
Last health check: api probe
Deploy failed, kraft-web is starting after 5 minutes
Last health check: web probe" "$(failures_printed)" "Failures printed"
}

test_web_that_stops_while_the_api_starts_fails_the_deploy() {
    set_up_deployed_host
    push_deployable_commit second
    answer_health after-deploy starting
    run_during_poll 10 "echo healthy > '$STUB_STATE/health-after-deploy'
    echo unhealthy > '$STUB_STATE/health-after-deploy-kraft-web'"

    run_failing_deploy

    assert_rolled_back
    assert_equal "Deploy failed, kraft-web is unhealthy after 5 minutes" "$(failures_printed)" "Failures printed"
}

test_web_that_does_not_exist_after_the_start_fails_the_deploy() {
    set_up_deployed_host
    push_deployable_commit second
    echo "touch '$STUB_STATE/missing-kraft-web'" > "$STUB_STATE/during-up"

    run_failing_deploy

    assert_contains "$STDERR" "Deploy failed, kraft-web is unknown after 5 minutes"
}

test_failing_up_starts_the_previous_version() {
    set_up_deployed_host
    push_deployable_commit second
    touch "$STUB_STATE/up-failure"

    run_failing_deploy

    assert_rolled_back
    assert_contains "$STDERR" "Deploy failed, the containers could not be started"
    assert_equal "" "$(stub_calls sleep)" "Polls for a version that did not start"
}

test_changed_migration_prevents_the_rollback() {
    set_up_deployed_host
    echo "second migration" > "$AUTHOR/$MIGRATIONS/Second.cs"
    push_deployable_commit second

    run_unhealthy_deploy

    assert_not_rolled_back "$MIGRATIONS is not the same as in commit $DEPLOYED_SHA"
}

test_uncommitted_migration_change_prevents_the_rollback() {
    set_up_deployed_host
    echo "edited" > "$HOST/$MIGRATIONS/First.cs"

    run_unhealthy_deploy --build

    assert_not_rolled_back "$MIGRATIONS is not the same as in commit $DEPLOYED_SHA"
}

test_untracked_migration_prevents_the_rollback() {
    set_up_deployed_host
    echo "untracked" > "$HOST/$MIGRATIONS/Untracked.cs"

    run_unhealthy_deploy --build

    assert_not_rolled_back "$MIGRATIONS is not the same as in commit $DEPLOYED_SHA"
}

test_moved_migrations_folder_prevents_the_rollback() {
    set_up_deployed_host
    git -C "$AUTHOR" mv "$MIGRATIONS" "src/Moved"
    push_deployable_commit second
    run_deploy
    DEPLOYED_SHA=$PUSHED_SHA
    push_deployable_commit third
    forget_stub_calls

    run_unhealthy_deploy

    assert_not_rolled_back "$MIGRATIONS is not the same as in commit $DEPLOYED_SHA"
}

test_unhealthy_api_before_the_build_prevents_the_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    answer_health before-build unhealthy

    run_unhealthy_deploy

    assert_not_rolled_back "kraft-api was not healthy before the build"
    assert_contains "$(stub_calls docker)" "docker tag sha256:running-kraft-api kraft-api:previous"
}

test_unhealthy_web_before_the_build_prevents_the_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health before-build starting

    run_unhealthy_deploy

    assert_not_rolled_back "kraft-web was not healthy before the build"
}

test_web_without_health_check_that_is_not_running_prevents_the_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health before-build exited

    run_unhealthy_deploy

    assert_not_rolled_back "kraft-web was not healthy before the build"
}

test_running_web_without_health_check_before_the_build_allows_the_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health before-build running

    run_unhealthy_deploy

    assert_rolled_back
}

test_missing_web_before_the_build_prevents_the_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    touch "$STUB_STATE/missing-kraft-web"

    run_unhealthy_deploy

    assert_not_rolled_back "kraft-web did not exist before the build"
}

test_unhealthy_containers_are_named_before_an_image_that_cannot_be_kept() {
    set_up_deployed_host
    push_deployable_commit second
    answer_health before-build unhealthy
    answer_web_health before-build unhealthy
    echo "kraft-api:previous" > "$STUB_STATE/tag-failure"

    run_unhealthy_deploy

    assert_not_rolled_back \
        "kraft-api was not healthy before the build" \
        "kraft-web was not healthy before the build" \
        "the image of kraft-api could not be tagged as kraft-api:previous"
}

test_image_that_cannot_be_kept_prevents_the_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    echo "kraft-web:previous" > "$STUB_STATE/tag-failure"

    run_unhealthy_deploy

    assert_not_rolled_back "the image of kraft-web could not be tagged as kraft-web:previous"
}

test_missing_deployed_commit_prevents_the_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    rm "$HOST/.last-deployed-commit"

    run_unhealthy_deploy

    assert_contains "$STDERR" "No rollback: .last-deployed-commit names no commit in the checkout"
    assert_equal "docker-compose up -d api web" "$(compose_changes | grep ' up ')" "Containers started"
    [ ! -e "$HOST/.last-deployed-commit" ] || fail "A deploy was recorded"
    assert_not_marked_as_failed
}

test_every_missing_rollback_condition_is_named() {
    set_up_deployed_host
    push_deployable_commit second
    DEPLOYED_SHA=1111111111111111111111111111111111111111
    echo "$DEPLOYED_SHA" > "$HOST/.last-deployed-commit"
    answer_health before-build unhealthy
    touch "$STUB_STATE/missing-kraft-web"

    run_unhealthy_deploy

    assert_not_rolled_back \
        "kraft-api was not healthy before the build" \
        "kraft-web did not exist before the build" \
        ".last-deployed-commit names no commit in the checkout"
}

test_rollback_that_does_not_turn_healthy_is_tried_again() {
    set_up_deployed_host
    push_deployable_commit second
    answer_health after-rollback unhealthy

    run_unhealthy_deploy

    assert_previous_version_started
    assert_rollback_failed
    assert_contains "$STDERR" "Rollback failed, kraft-api is unhealthy after 5 minutes"
    assert_equal 120 "$(stub_calls sleep | wc -l)" "Polls for both versions"

    forget_stub_calls
    rm "$STUB_STATE"/health-*
    run_deploy
    assert_deployed "$PUSHED_SHA"
}

test_rollback_whose_web_does_not_turn_healthy_fails() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health after-rollback unhealthy

    run_unhealthy_deploy

    assert_previous_version_started
    assert_rollback_failed
    assert_contains "$STDERR" "Rollback failed, kraft-web is unhealthy after 5 minutes"
    [[ "$STDERR" != *"Rollback failed, kraft-api"* ]] || fail "The healthy API was named: $STDERR"
}

test_rollback_to_a_running_web_without_health_check_succeeds() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health after-rollback running

    run_unhealthy_deploy

    assert_rolled_back
    assert_equal 60 "$(stub_calls sleep | wc -l)" "Polls before the rollback"
}

test_rollback_to_a_restarting_web_without_health_check_fails() {
    set_up_deployed_host
    push_deployable_commit second
    answer_web_health after-rollback restarting

    run_unhealthy_deploy

    assert_rollback_failed
    assert_contains "$STDERR" "Rollback failed, kraft-web is restarting after 5 minutes"
}

test_failing_up_of_the_rollback_fails_it_without_a_wait() {
    set_up_deployed_host
    push_deployable_commit second
    touch "$STUB_STATE/up-failure" "$STUB_STATE/rollback-up-failure"

    run_failing_deploy

    assert_previous_version_started
    assert_rollback_failed
    assert_equal "" "$(stub_calls sleep)" "Polls for a version that did not start"
}

test_failing_tag_fails_the_rollback_before_containers_start() {
    set_up_deployed_host
    push_deployable_commit second
    echo "host_api" > "$STUB_STATE/tag-failure"

    run_unhealthy_deploy

    assert_rollback_failed
    assert_equal "docker-compose up -d api web" "$(compose_changes | grep ' up ')" "Containers started"
}

test_missing_previous_compose_file_fails_the_rollback_before_containers_start() {
    set_up_deployed_host
    git -C "$AUTHOR" rm -q docker-compose.yml
    push_commit second
    git -C "$HOST" pull -q origin main
    run_deploy --build
    DEPLOYED_SHA=$PUSHED_SHA
    push_deployable_commit third
    forget_stub_calls

    run_unhealthy_deploy

    assert_rollback_failed
    assert_equal "docker-compose up -d api web" "$(compose_changes | grep ' up ')" "Containers started"
}

test_failed_build_starts_no_rollback() {
    set_up_deployed_host
    push_deployable_commit second
    touch "$STUB_STATE/build-failure"

    run_failing_deploy

    assert_equal "docker-compose build api" "$(compose_changes)" "Compose calls that change something"
    assert_equal "$DEPLOYED_SHA" "$(deployed_commit)" "Last deployed commit"
    assert_not_marked_as_failed
}

test_first_deploy_works_without_containers() {
    set_up_deployed_host
    push_deployable_commit second
    rm "$HOST/.last-deployed-commit"
    touch "$STUB_STATE/missing-kraft-api" "$STUB_STATE/missing-kraft-web"
    # The containers exist once they are started.
    cat > "$STUB_STATE/during-up" <<HOOK
rm "$STUB_STATE/missing-kraft-api" "$STUB_STATE/missing-kraft-web"
HOOK

    run_deploy

    assert_deployed "$PUSHED_SHA"
    assert_equal "" "$(stub_calls 'docker tag')" "Images tagged"
}

test_scheduled_run_skips_the_failed_commit() {
    set_up_rolled_back_host
    touch "$HOST/untracked"

    run_deploy

    assert_equal 1 "$(wc -l < "$TEST_DIR/stdout")" "Lines printed"
    assert_contains "$STDOUT" "Commit $PUSHED_SHA failed to deploy"
    assert_contains "$STDOUT" "deploy.sh --build"
    assert_equal "" "$(compose_changes)" "Compose calls that change something"
    assert_equal "" "$(stub_calls docker)" "Docker calls"
    assert_github_not_asked
    assert_equal "$DEPLOYED_SHA" "$(deployed_commit)" "Last deployed commit"
    assert_equal "$PUSHED_SHA" "$(failed_commit)" "Failed commit"
    [ -e "$HOST/untracked" ] || fail "The checkout was cleaned"
}

test_scheduled_run_names_the_failed_commit_when_it_is_also_the_deployed_one() {
    set_up_deployed_host
    run_unhealthy_deploy --build
    forget_stub_calls

    run_deploy

    assert_contains "$STDOUT" "Commit $DEPLOYED_SHA failed to deploy"
    assert_equal "" "$(compose_changes)" "Compose calls that change something"
}

test_newer_commit_is_deployed_after_a_failed_one() {
    set_up_rolled_back_host
    push_deployable_commit third

    run_deploy

    assert_deployed "$PUSHED_SHA"
    assert_not_marked_as_failed
}

test_failed_commit_is_kept_when_the_build_of_a_newer_one_fails() {
    set_up_rolled_back_host
    local failed=$PUSHED_SHA
    push_deployable_commit third
    touch "$STUB_STATE/build-failure"

    run_failing_deploy

    assert_equal "$PUSHED_SHA" "$(git -C "$HOST" rev-parse HEAD)" "Commit checked out"
    assert_equal "$failed" "$(failed_commit)" "Failed commit"
}

test_newer_failed_commit_replaces_the_older_one() {
    set_up_rolled_back_host
    push_deployable_commit third

    run_unhealthy_deploy

    assert_rolled_back
}

test_build_option_deploys_the_failed_commit() {
    set_up_rolled_back_host

    run_deploy --build

    assert_deployed "$PUSHED_SHA"
    assert_not_marked_as_failed
}
