#!/usr/bin/env bash
# Restores a results.kraft.is production dump into the kraft-sql container on the
# deployment host and brings its schema up to the current migrations.
#
# Usage: ./restore-db.sh [/path/to/resultskraftisdev_*.zip | /path/to/backup.bak]
#
# Runs from the dev machine. Docker commands target KRAFT_DOCKER_HOST (default
# ssh://tower) so the restore, migrations and API restart all happen on the host.
# Set KRAFT_DOCKER_HOST= (empty) to target the local Docker daemon instead.
# Unless the target is the local daemon, the script asks for the database name before it changes anything.
set -euo pipefail

readonly CONTAINER_NAME='kraft-sql'
readonly API_CONTAINER_NAME='kraft-api'
readonly DB_NAME='kraft-db'
readonly SQLCMD='/opt/mssql-tools18/bin/sqlcmd'
readonly DATA_DIR='/var/opt/mssql/data'
readonly BACKUP_DEST="$DATA_DIR/backup.bak"
readonly LOGICAL_DATA='resultskraftisdev'
readonly LOGICAL_LOG='resultskraftisdev_log'
# The production schema predates EF, so the initial migration is recorded as already applied.
readonly BASELINE_MIGRATION='20251127130413_InitialMigration'
readonly BASELINE_PRODUCT_VERSION='10.0.0'
readonly WEBAPI_PROJECT='src/KRAFT.Results.WebApi'
readonly DUMP_PATTERN='resultskraftisdev_*.zip'

export DOCKER_HOST="${KRAFT_DOCKER_HOST-ssh://tower}"
[[ -z "$DOCKER_HOST" ]] && unset DOCKER_HOST

cd "$(dirname "$0")"

fail() {
    echo "Error: $*" >&2
    exit 1
}

downloads_dir() {
    if command -v cmd.exe >/dev/null && command -v wslpath >/dev/null; then
        local windows_profile
        windows_profile=$(cmd.exe /c 'echo %USERPROFILE%' 2>/dev/null < /dev/null | tr -d '\r')
        if [[ -n "$windows_profile" ]]; then
            wslpath "$windows_profile/Downloads"
            return
        fi
    fi
    echo "$HOME/Downloads"
}

find_latest_dump() {
    local downloads
    downloads=$(downloads_dir)
    find "$downloads" -maxdepth 1 -type f -name "$DUMP_PATTERN" -printf '%T@ %p\n' 2>/dev/null < /dev/null \
        | sort -rn | head -n 1 | cut -d' ' -f2-
}

# Runs SQL read from stdin as sa inside the container. The SA password never leaves the container.
run_sql() {
    docker exec -i "$CONTAINER_NAME" sh -c \
        'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" exec "$0" -S localhost -U sa -C -b -i /dev/stdin "$@"' \
        "$SQLCMD" "$@"
}

# Streams stdin into a file inside the container.
copy_into_container() {
    docker exec -i "$CONTAINER_NAME" sh -c 'cat > "$0"' "$1"
}

remove_from_container() {
    docker exec "$CONTAINER_NAME" rm -f "$@" < /dev/null
}

# Prints a host,port that reaches SQL Server from this machine. On an ssh:// Docker host the
# container publishes no port, so a tunnel is opened to its address on the Docker network.
open_db_endpoint() {
    if [[ "${DOCKER_HOST:-}" != ssh://* ]]; then
        echo "127.0.0.1,$(docker port "$CONTAINER_NAME" 1433 < /dev/null | head -n 1 | sed 's/.*://')"
        return
    fi

    local container_ip local_port
    container_ip=$(docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' \
        "$CONTAINER_NAME" < /dev/null | awk '{print $1}')
    [[ -n "$container_ip" ]] || fail "Could not determine the IP of '$CONTAINER_NAME'."
    local_port=$((20000 + RANDOM % 20000))
    ssh -M -S "$tunnel_socket" -f -N -o ExitOnForwardFailure=yes \
        -L "127.0.0.1:$local_port:$container_ip:1433" "$ssh_target" < /dev/null >&2
    echo "127.0.0.1,$local_port"
}

confirm_replacement() {
    echo "This replaces database '$DB_NAME' in container '$CONTAINER_NAME' on $target with $backup_file." >&2
    echo 'Everything entered since the dump was made is lost.' >&2
    [[ -t 0 ]] || fail 'Nothing was changed. Typing the database name needs a terminal on standard input.'

    local answer
    IFS= read -r -p 'Type the database name to continue: ' answer || answer=''
    [[ "$answer" == "$DB_NAME" ]] || fail 'Nothing was changed. The database name was not typed.'
}

if [[ $# -gt 1 ]]; then
    echo "Usage: $0 [/path/to/dump.zip]" >&2
    exit 1
fi

backup_file="${1:-$(find_latest_dump)}"
[[ -n "$backup_file" ]] || fail "No $DUMP_PATTERN found in $(downloads_dir). Pass the dump path explicitly."
[[ -f "$backup_file" ]] || fail "File not found: $backup_file"
echo "Using backup: $backup_file"

if [[ "$backup_file" == *.zip ]]; then
    entry_count=$(unzip -Z1 "$backup_file" < /dev/null | grep -cv '/$' || true)
    [[ "$entry_count" -eq 1 ]] || fail "Expected exactly one file in $backup_file, found $entry_count."
fi

# The current Docker context can be remote while DOCKER_HOST is unset, so ask Docker for the endpoint.
endpoint=$(docker context inspect --format '{{.Endpoints.docker.Host}}' 2>/dev/null < /dev/null) || endpoint=''
is_local=false
if [[ "$endpoint" == unix://* || "$endpoint" == npipe://* ]]; then
    is_local=true
    target='local'
else
    target="${endpoint:-unknown${DOCKER_HOST:+ ($DOCKER_HOST)}}"
fi

echo "Target Docker host: $target"
running=$(docker inspect --format '{{.State.Running}}' "$CONTAINER_NAME" 2>/dev/null < /dev/null || echo 'missing')
[[ "$running" == 'true' ]] || fail "Container '$CONTAINER_NAME' is not running on $target (state: $running)."
[[ "$is_local" == true ]] || confirm_replacement

tunnel_socket=''
ssh_target=''
if [[ "${DOCKER_HOST:-}" == ssh://* ]]; then
    ssh_target="${DOCKER_HOST#ssh://}"
    tunnel_socket="${TMPDIR:-/tmp}/kraft-restore-db-$$.sock"
fi
cleanup() {
    remove_from_container "$BACKUP_DEST" 2>/dev/null || true
    if [[ -n "$tunnel_socket" ]]; then
        ssh -S "$tunnel_socket" -O exit "$ssh_target" 2>/dev/null < /dev/null || true
    fi
}
trap cleanup EXIT

echo 'Building WebApi...'
dotnet build "$WEBAPI_PROJECT" --nologo -v quiet < /dev/null

echo 'Copying backup into container...'
if [[ "$backup_file" == *.zip ]]; then
    unzip -p "$backup_file" < /dev/null | copy_into_container "$BACKUP_DEST"
else
    copy_into_container "$BACKUP_DEST" < "$backup_file"
fi

echo 'Restoring database...'
run_sql <<SQL
IF DB_ID(N'$DB_NAME') IS NOT NULL
    ALTER DATABASE [$DB_NAME] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
RESTORE DATABASE [$DB_NAME]
FROM DISK = N'$BACKUP_DEST'
WITH
    MOVE N'$LOGICAL_DATA' TO N'$DATA_DIR/kraft-db.mdf',
    MOVE N'$LOGICAL_LOG' TO N'$DATA_DIR/kraft-db.ldf',
    REPLACE,
    STATS = 10;
ALTER DATABASE [$DB_NAME] SET MULTI_USER;
SQL

echo "Seeding $BASELINE_MIGRATION baseline..."
run_sql -d "$DB_NAME" <<SQL
IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'$BASELINE_MIGRATION')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'$BASELINE_MIGRATION', N'$BASELINE_PRODUCT_VERSION');
SQL

echo 'Applying migrations...'
# An idempotent `migrations script` cannot be used: SQL Server compiles each batch up front,
# so raw-SQL migration steps that touch a column added earlier in the script fail to compile.
db_endpoint=$(open_db_endpoint)
sa_password=$(docker exec "$CONTAINER_NAME" printenv MSSQL_SA_PASSWORD < /dev/null)
connection_string="Server=$db_endpoint;Database=$DB_NAME;User Id=sa;Password=$sa_password;TrustServerCertificate=True"
dotnet ef database update --no-build --project "$WEBAPI_PROJECT" --connection "$connection_string" < /dev/null

# The API caches record reference data in memory, which is stale after a restore.
echo "Restarting $API_CONTAINER_NAME..."
docker restart "$API_CONTAINER_NAME" < /dev/null >/dev/null

echo "Database '$DB_NAME' restored and migrations applied on $target."
