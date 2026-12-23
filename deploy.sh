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

DEPLOYED_COMMIT_FILE=".last-deployed-commit"
BUILD_CACHE_LIMIT="5GB"
MIN_FREE_MB=5000

docker_free_mb() {
    df --output=avail -BM "$(docker info -f '{{.DockerRootDir}}')" | tail -n 1 | tr -dc '0-9'
}

# The database lives on the same disk as the build cache, so a build that fills the disk
# takes the site down. Pruning itself needs free space, so it has to happen before the build.
ensure_build_space() {
    docker builder prune -af --max-used-space "$BUILD_CACHE_LIMIT" > /dev/null || true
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

if [ "$1" = "--build" ]; then
    ensure_build_space
    echo "$(date): Building and starting containers..."
    $COMPOSE build api
    $COMPOSE build web
    $COMPOSE up -d api web
    git rev-parse HEAD > "$DEPLOYED_COMMIT_FILE"
    docker image prune -f > /dev/null
    echo "$(date): Deploy complete"
    exit 0
fi
git fetch origin main
REMOTE=$(git rev-parse origin/main)
DEPLOYED=$(cat "$DEPLOYED_COMMIT_FILE" 2>/dev/null || true)
if [ "$DEPLOYED" != "$REMOTE" ]; then
    echo "$(date): Changes detected, deploying..."
    git reset --hard origin/main
    git clean -fd -e "$DEPLOYED_COMMIT_FILE"
    exec "$0" --build
fi
