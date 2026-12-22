# Populate the database with a production backup

1. Export the database dump from [Plesk](https://plesk8600.is.cc:8443/smb/database/list) and download the zip file.
1. Run the restore script from your dev machine:

    ```bash
    ./restore-db.sh                    # newest resultskraftisdev_*.zip in Downloads
    ./restore-db.sh /path/to/dump.zip  # or an explicit dump
    ```

    The script targets the `kraft-sql` container on `tower` over SSH (`ssh tower` must work).
    It backs up the current database to `kraft-db-pre-restore.bak` in the container, restores the dump to `kraft-db`, applies EF migrations through an SSH tunnel, and restarts `kraft-api`.

1. To restore into the local Aspire container instead, start the AppHost and point the script at the local Docker daemon:

    ```bash
    dotnet run --project src/KRAFT.Results.AppHost
    KRAFT_DOCKER_HOST= ./restore-db.sh
    ```

# Deploy

`deploy.sh` builds and starts the `api` and `web` containers.
The API applies any pending EF migrations at startup, before it serves requests, so a deploy needs no manual migration step.
A failed migration stops the API from starting.
