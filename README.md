# Populate the database with a production backup

1. Export the database dump from [Plesk](https://plesk8600.is.cc:8443/smb/database/list) and download the zip file.
1. Run the restore script from your dev machine:

    ```bash
    ./restore-db.sh                    # newest resultskraftisdev_*.zip in Downloads
    ./restore-db.sh /path/to/dump.zip  # or an explicit dump
    ```

    The script targets the `kraft-sql` container on `tower` over SSH (`ssh tower` must work).
    It replaces `kraft-db` with the dump without backing it up first, applies EF migrations through an SSH tunnel, and restarts `kraft-api`.

1. To restore into the local Aspire container instead, start the AppHost and point the script at the local Docker daemon:

    ```bash
    dotnet run --project src/KRAFT.Results.AppHost
    KRAFT_DOCKER_HOST= ./restore-db.sh
    ```

# Deploy

`deploy.sh` builds and starts the `api` and `web` containers.
It clears the Docker build cache after each deploy, and it skips the build when less than 5 GB is free on the Docker disk even with the cache cleared.
The API applies any pending EF migrations at startup, before it serves requests, so a deploy needs no manual migration step.
At startup it also hashes any stored passwords that are still plain text, before it serves requests.
A failed migration stops the API from starting.
The API container reports healthy only when `/healthz` returns 200, which needs the database to be reachable.
After starting the containers, `deploy.sh` waits up to 5 minutes for `kraft-api` to turn healthy before it records the deployed commit in `.last-deployed-commit` and prints "Deploy complete".
Otherwise it prints why, with the last health check result, exits non-zero and leaves `.last-deployed-commit` unchanged, so the next run deploys again.
A migration that takes longer than 5 minutes therefore counts as a failed deploy until a later run finds the API healthy.
