# Populate the database with a production backup

1. Export the database dump from [Plesk](https://plesk8600.is.cc:8443/smb/database/list) and download the zip file.
1. Run the restore script from your dev machine:

    ```bash
    ./restore-db.sh                    # newest resultskraftisdev_*.zip in Downloads
    ./restore-db.sh /path/to/dump.zip  # or an explicit dump
    ```

    The script targets the `kraft-sql` container on `tower` over SSH (`ssh tower` must work).
    It replaces `kraft-db` with the dump without backing it up first, applies EF migrations through an SSH tunnel, and restarts `kraft-api`.

    Before it changes anything, it prints the Docker host, the container and database it will replace and the dump it will use, warns that everything entered since the dump was made is lost, and asks you to type the database name, `kraft-db`.
    Anything else, or running the script without a terminal, stops it with nothing changed.
    It asks this for every target except the local Docker daemon, that is, unless the endpoint Docker uses starts with `unix://` or `npipe://`.
    No option or environment variable skips the question.

1. To restore into the local Aspire container instead, start the AppHost and point the script at the local Docker daemon:

    ```bash
    dotnet run --project src/KRAFT.Results.AppHost
    KRAFT_DOCKER_HOST= ./restore-db.sh
    ```

    A restore into the local Docker daemon does not ask.
    With `KRAFT_DOCKER_HOST` empty, Docker uses its current context, so the script still asks when that context is remote.

# Deploy

`deploy.sh` builds and starts the `api` and `web` containers.
It clears the Docker build cache after each deploy, and it skips the build when less than 5 GB is free on the Docker disk even with the cache cleared.
The API applies any pending EF migrations at startup, before it serves requests, so a deploy needs no manual migration step.
At startup it also hashes any stored passwords that are still plain text, before it serves requests.
A failed migration stops the API from starting.
The API container reports healthy only when `/healthz` returns 200, which needs the database to be reachable.
The web container reports healthy when its own `/healthz` returns 200, which asks neither the API nor the database.
After starting the containers, `deploy.sh` waits up to 5 minutes for both `kraft-api` and `kraft-web` to be healthy before it records the deployed commit in `.last-deployed-commit` and prints "Deploy complete".
Otherwise it prints why, with the last health check result of each container that is not healthy, starts the previous version again when it can (see below), exits non-zero and leaves `.last-deployed-commit` unchanged.
A migration that takes longer than 5 minutes therefore counts as a failed deploy until a later run finds both containers healthy.
A container without a health check counts as healthy while it is running, because the `docker-compose.yml` of an older version may have none for `kraft-web`.

Before each build, `deploy.sh` tags the images of the existing `kraft-api` and `kraft-web` containers as `kraft-api:previous` and `kraft-web:previous`.
When the new version does not start or one of the two containers does not turn healthy, it starts those images again, with the `docker-compose.yml` of the commit in `.last-deployed-commit`, and waits up to 5 minutes for both containers again.
The checkout and `.env` stay as they are.
It does this only when all of these hold; otherwise it leaves the containers as they are and prints a "No rollback" line for each one that does not:

- `kraft-api` and `kraft-web` existed and were healthy before the build, and their images could be tagged.
- `.last-deployed-commit` names a commit that exists in the checkout.
- `src/KRAFT.Results.WebApi/Migrations` in the checkout, uncommitted files included, is the same as in that commit. An older build is not known to work with a newer schema.

After a rollback the failed commit is written to `.failed-commit`, and scheduled runs leave the site alone while `origin/main` is at that commit.
A newer commit on `origin/main` is deployed as usual, and `deploy.sh --build` ignores the file, so use it to try the same commit again.
A successful deploy deletes the file.
When there is no rollback, or the previous version does not turn healthy either ("Rollback failed"), the commit is not marked and the next scheduled run deploys it again.

Without arguments, as on a schedule, `deploy.sh` deploys the newest commit on `origin/main`, and only when a `build` check from GitHub Actions has succeeded for that commit.
One successful check is enough when the commit has several, for example from the push and from the nightly run.
An older commit is never deployed in its place.
The script reads the checks from GitHub with `curl`, which must be installed on the host; it needs no token.
Without a successful check it prints "has no successful build check".
When GitHub gives no answer within 20 seconds or answers with an error, or `curl` is missing, it prints that the build check "could not be read".
Either way it leaves the checkout, the containers and `.last-deployed-commit` as they are and exits 0, so the next scheduled run asks again.

- When `main` is red, rerun the failed jobs or merge a fix. To deploy anyway, bring the checkout up to date (`git fetch origin main && git reset --hard origin/main`) and run `deploy.sh --build`, which does not ask GitHub.
- When the newest commit has no `build` check, run the `.NET` workflow on `main` by hand. A commit merged by Dependabot's auto-merge starts no run of its own, so otherwise it waits for the nightly run or the next commit.

A restart freezes every screen at the venue for a moment, so the automatic deploy waits while a meet is being run.
When `deploy.sh` finds a new commit it first asks the API, through `docker exec` into `kraft-api`, whether a platform is running (`GET /platforms/running`): a platform of a meet ongoing today whose last action was within the last 2 hours and which still has lifts left.
If one is, the script prints "A platform is running at a meet, waiting with the deploy", leaves the checkout and `.last-deployed-commit` as they are and exits 0, so the next scheduled run tries again.
If none is, or the API gives no answer within 10 seconds, answers with an error or is not running, the script goes on to the build check.
To deploy anyway during a meet, for example to ship a fix, bring the checkout up to date (`git fetch origin main && git reset --hard origin/main`) and run `deploy.sh --build`, which builds and starts the checkout without asking.
