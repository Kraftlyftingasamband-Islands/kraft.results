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

A restart freezes every screen at the venue for a moment, so the automatic deploy waits while a meet is being run.
When `deploy.sh` finds a new commit it first asks the API, through `docker exec` into `kraft-api`, whether a platform is running (`GET /platforms/running`): a platform of a meet ongoing today whose last action was within the last 2 hours and which still has lifts left.
If one is, the script prints "A platform is running at a meet, waiting with the deploy", leaves the checkout and `.last-deployed-commit` as they are and exits 0, so the next scheduled run tries again.
If none is, or the API gives no answer within 10 seconds, answers with an error or is not running, the script deploys as usual.
To deploy anyway during a meet, for example to ship a fix, bring the checkout up to date (`git fetch origin main && git reset --hard origin/main`) and run `deploy.sh --build`, which builds and starts the checkout without asking.
