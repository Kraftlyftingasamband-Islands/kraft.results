#!/bin/bash
set -e

if [ -z "$KRAFT_DEPLOY_LOCKED" ]; then
    exec 9> /tmp/kraft-deploy.lock
    flock -n 9 || exit 0
    export KRAFT_DEPLOY_LOCKED=1
fi

if docker-compose version &>/dev/null 2>&1; then
    COMPOSE="docker-compose"
elif docker compose version &>/dev/null 2>&1; then
    COMPOSE="docker compose"
else
    echo "Error: docker compose not found" >&2
    exit 1
fi

cd "$(dirname "$0")"

GITHUB_REPO="Kraftlyftingasamband-Islands/kraft.results"
DEPLOYED_COMMIT_FILE=".last-deployed-commit"
FAILED_COMMIT_FILE=".failed-commit"
MIN_FREE_MB=5000

docker_free_mb() {
    df --output=avail -BM "$(docker info -f '{{.DockerRootDir}}')" | tail -n 1 | tr -dc '0-9'
}

# The database lives on the same disk as the build cache, so a build that fills the disk
# takes the site down. Failed builds leave their cache behind, and pruning itself needs free
# space, so low space has to be handled before the build.
ensure_build_space() {
    if [ "$(docker_free_mb)" -lt "$MIN_FREE_MB" ]; then
        docker builder prune -af > /dev/null || true
    fi

    local free_mb
    free_mb=$(docker_free_mb)
    if [ "$free_mb" -lt "$MIN_FREE_MB" ]; then
        echo "$(date): Skipping build, only ${free_mb} MB free on the Docker disk (need ${MIN_FREE_MB} MB)" >&2
        exit 1
    fi
}

API_CONTAINER="kraft-api"
WEB_CONTAINER="kraft-web"
HEALTH_WAIT_SECONDS=300
HEALTH_POLL_SECONDS=5

# Without a health check, as in an older docker-compose.yml, the container's status takes the place of its health.
container_health() {
    docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' "$1" 2>/dev/null || true
}

is_healthy() {
    [ "$1" = "healthy" ] || [ "$1" = "running" ]
}

# Each entry's output is printed as JSON so a multi-line output stays on one line.
last_health_check() {
    docker inspect -f '{{if .State.Health}}{{range .State.Health.Log}}{{.End}} exit {{.ExitCode}} {{json .Output}}{{"\n"}}{{end}}{{end}}' "$1" 2>/dev/null | grep -v '^$' | tail -n 1 || true
}

# Takes the start of the message, the container and its health.
report_unless_healthy() {
    if is_healthy "$3"; then
        return
    fi
    echo "$(date): $1, $2 is ${3:-unknown} after $((HEALTH_WAIT_SECONDS / 60)) minutes" >&2
    last_health_check "$2" | sed 's/^/Last health check: /' >&2
}

# Both containers have to be healthy in the same poll, because one can stop while the other is still starting.
# The first argument starts the message for each container that does not turn healthy.
wait_for_healthy_containers() {
    local waited=0
    local api_health web_health
    while true; do
        api_health=$(container_health "$API_CONTAINER")
        web_health=$(container_health "$WEB_CONTAINER")
        if is_healthy "$api_health" && is_healthy "$web_health"; then
            return 0
        fi
        if [ "$waited" -ge "$HEALTH_WAIT_SECONDS" ]; then
            break
        fi
        sleep "$HEALTH_POLL_SECONDS"
        waited=$((waited + HEALTH_POLL_SECONDS))
    done

    report_unless_healthy "$1" "$API_CONTAINER" "$api_health"
    report_unless_healthy "$1" "$WEB_CONTAINER" "$web_health"
    return 1
}

MIGRATIONS_DIR="src/KRAFT.Results.WebApi/Migrations"
ROLLBACK_COMPOSE_FILE=".rollback-compose.yml"
ROLLBACK_BLOCKERS=()
declare -A COMPOSE_TAGS

# A build moves the Compose tag to the new image, and the prune after a deploy removes images without a tag.
keep_previous_image() {
    local container=$1
    local image_id compose_tag
    read -r image_id compose_tag < <(docker inspect --type container -f '{{.Image}} {{.Config.Image}}' "$container" 2>/dev/null) || true
    if [ -z "$image_id" ]; then
        ROLLBACK_BLOCKERS+=("$container did not exist before the build")
    elif ! docker tag "$image_id" "$container:previous"; then
        ROLLBACK_BLOCKERS+=("the image of $container could not be tagged as $container:previous")
    fi
    COMPOSE_TAGS[$container]=$compose_tag
}

# Compares with the files in the checkout, because those are what the images are built from. Untracked files include
# ignored ones for the same reason. A missing folder has moved, and comparing its old path would find no difference.
migrations_unchanged_since() {
    local untracked
    [ -d "$MIGRATIONS_DIR" ] &&
        git diff --quiet "$1" -- "$MIGRATIONS_DIR" &&
        untracked=$(git ls-files --others -- "$MIGRATIONS_DIR") &&
        [ -z "$untracked" ]
}

# Has to run before the build. Fills ROLLBACK_BLOCKERS with every reason why the running version cannot be started again.
keep_previous_version() {
    if ! is_healthy "$(container_health "$API_CONTAINER")"; then
        ROLLBACK_BLOCKERS+=("$API_CONTAINER was not healthy before the build")
    fi
    local web_health
    web_health=$(container_health "$WEB_CONTAINER")
    # No health means no container, which keep_previous_image reports.
    if [ -n "$web_health" ] && ! is_healthy "$web_health"; then
        ROLLBACK_BLOCKERS+=("$WEB_CONTAINER was not healthy before the build")
    fi
    keep_previous_image "$API_CONTAINER"
    keep_previous_image "$WEB_CONTAINER"

    if ! git cat-file -e "$DEPLOYED^{commit}" 2>/dev/null; then
        ROLLBACK_BLOCKERS+=("$DEPLOYED_COMMIT_FILE names no commit in the checkout")
    elif ! migrations_unchanged_since "$DEPLOYED"; then
        ROLLBACK_BLOCKERS+=("$MIGRATIONS_DIR is not the same as in commit $DEPLOYED")
    fi
}

# The steps are chained because "set -e" has no effect in a function called from an "if".
start_previous_version() {
    trap 'rm -f "$ROLLBACK_COMPOSE_FILE"' EXIT
    git show "$DEPLOYED:docker-compose.yml" > "$ROLLBACK_COMPOSE_FILE" &&
        docker tag "$API_CONTAINER:previous" "${COMPOSE_TAGS[$API_CONTAINER]}" &&
        docker tag "$WEB_CONTAINER:previous" "${COMPOSE_TAGS[$WEB_CONTAINER]}" &&
        $COMPOSE -f "$ROLLBACK_COMPOSE_FILE" --project-directory . up -d --no-build api web
}

# Takes the commit that failed. An older build is not known to work with a newer schema, so a deploy that changes the
# migrations is never rolled back.
roll_back() {
    if [ "${#ROLLBACK_BLOCKERS[@]}" -gt 0 ]; then
        printf 'No rollback: %s\n' "${ROLLBACK_BLOCKERS[@]}" >&2
        return
    fi

    echo "$(date): Starting the previous version again..." >&2
    if ! start_previous_version; then
        echo "$(date): Rollback failed, the previous version could not be started" >&2
        return
    fi
    if wait_for_healthy_containers "Rollback failed"; then
        echo "$1" > "$FAILED_COMMIT_FILE"
        echo "$(date): Commit $1 failed, commit $DEPLOYED is running again" >&2
    fi
}

start_new_version() {
    if ! $COMPOSE up -d api web; then
        echo "$(date): Deploy failed, the containers could not be started" >&2
        return 1
    fi
    wait_for_healthy_containers "Deploy failed"
}

# A restart freezes every screen at the venue for a moment, so the automatic deploy waits while a meet is being run.
# The runtime image has bash but neither curl nor wget. Anything but a clear yes (no answer within 10 seconds, an
# error status, a stopped container) counts as no, so a broken check never holds deploys back.
platform_running() {
    timeout 10 docker exec "$API_CONTAINER" bash -c '
        exec 3<>/dev/tcp/localhost/8080 || exit 1
        printf "GET /platforms/running HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n" >&3
        response=$(cat <&3)
        head -n 1 <<< "$response" | grep -q " 200 " && grep -q "\"running\":true" <<< "$response"
    ' 2>/dev/null
}

# Prints "yes" when a build check of the commit has succeeded, "no" when none has and "unreadable" when GitHub gives
# no answer. App 15368 is GitHub Actions, so a check that another app names "build" does not count. A quote inside a
# JSON string is escaped, so text in a check's output cannot match.
build_check_passed() {
    local url="https://api.github.com/repos/$GITHUB_REPO/commits/$1/check-runs?check_name=build&app_id=15368&filter=latest"
    local response
    if ! command -v curl > /dev/null || ! response=$(curl -fsSL --max-time 20 "$url"); then
        echo "unreadable"
    elif grep -q '"conclusion": *"success"' <<< "$response"; then
        echo "yes"
    else
        echo "no"
    fi
}

DEPLOYED=$(cat "$DEPLOYED_COMMIT_FILE" 2>/dev/null || true)

if [ "$1" = "--build" ]; then
    ensure_build_space
    COMMIT=$(git rev-parse HEAD)
    keep_previous_version
    echo "$(date): Building and starting containers..."
    $COMPOSE build api
    $COMPOSE build web
    if ! start_new_version; then
        roll_back "$COMMIT"
        exit 1
    fi
    echo "$COMMIT" > "$DEPLOYED_COMMIT_FILE"
    rm -f "$FAILED_COMMIT_FILE"
    docker image prune -f > /dev/null
    docker builder prune -af > /dev/null || true
    echo "$(date): Deploy complete"
    exit 0
fi
git fetch origin main
REMOTE=$(git rev-parse origin/main)
if [ "$(cat "$FAILED_COMMIT_FILE" 2>/dev/null || true)" = "$REMOTE" ]; then
    echo "$(date): Commit $REMOTE failed to deploy and was rolled back, waiting for a newer commit (run deploy.sh --build to deploy anyway)"
    exit 0
fi
if [ "$DEPLOYED" != "$REMOTE" ]; then
    if platform_running; then
        echo "$(date): A platform is running at a meet, waiting with the deploy (run deploy.sh --build to deploy anyway)"
        exit 0
    fi
    case "$(build_check_passed "$REMOTE")" in
        yes) ;;
        no)
            echo "$(date): Commit $REMOTE has no successful build check, waiting with the deploy (run deploy.sh --build to deploy anyway)"
            exit 0
            ;;
        *)
            echo "$(date): The build check of commit $REMOTE could not be read, waiting with the deploy (run deploy.sh --build to deploy anyway)"
            exit 0
            ;;
    esac
    echo "$(date): Changes detected, deploying..."
    git reset --hard "$REMOTE"
    git clean -fd -e "$DEPLOYED_COMMIT_FILE" -e "$FAILED_COMMIT_FILE"
    exec "$0" --build
fi
