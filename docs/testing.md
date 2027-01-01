# Testing

**xUnit 3 + Shouldly**. Pick the test project by what the test needs:

| Tests | Use for | Needs Docker |
| --- | --- | --- |
| `KRAFT.Results.WebApi.UnitTests` | rules and value objects of the API that need no database | no |
| `KRAFT.Results.WebApi.IntegrationTests` | endpoints, queries, migrations and anything else that needs SQL Server | yes |
| `KRAFT.Results.Web.Client.Tests` | components and client code, with bUnit and a fake HTTP handler ([component tests](#component-tests)) | no |
| `KRAFT.Results.Web.E2ETests` | what only a browser shows, such as focus, keys, printing and reconnecting ([E2E tests](#e2e-tests)) | yes |
| `tests/scripts` | the shell scripts ([shell script tests](#shell-script-tests)) | no |

## Integration tests

They use Testcontainers.MsSql and hit a real SQL Server container.

- `SqlServerFixture` — spins up one SQL Server container for the test run
- `CollectionFixture` — gets one migrated database per test collection, seeds base data (users/roles, a club, an athlete, age and weight categories, eras, a meet and its participations) and hands out HTTP clients
- `IntegrationTestFactory` — `WebApplicationFactory<Program>` with test DB
- `Builders/` — builder pattern for commands (e.g. `CreateAthleteCommandBuilder`)

## Test databases

Applying every migration is slow, so it happens once per test run. When a test first needs a migrated database, `SqlServerFixture` applies the migrations to an empty template database and backs it up. `SqlServerFixture.CreateMigratedDatabaseAsync()` restores a new database from that backup and returns its connection string. The database holds only what the migrations insert, no test data.

- Most tests use the database of their collection, which `CollectionFixture` gets from that method and seeds with base data.
- A test that needs a database of its own calls the method and drops the database when it finishes.
- A test of a migration does not use the method. It starts from an empty database made with `CREATE DATABASE`, migrates to the migration before the one it tests, inserts its rows, and then applies the tested migration.

Only `SqlServerFixture` and tests of migrations call `Database.MigrateAsync()`.

## API hosts

Starting a host is slow, so `CollectionFixture` starts at most one for each of these variants, when a test first needs it, and reuses it until the collection ends:

| Signed in as | Get a client with |
| --- | --- |
| nobody (`Factory`) | `Factory.CreateClient()` |
| admin | `CreateAuthorizedHttpClient()` |
| user without admin rights | `CreateNonAdminAuthorizedHttpClient()` |
| user without a name claim | `CreateNoNameClaimHttpClient()` |
| admin, with record computation | `CreateAuthorizedHttpClientWithRecordComputation()`, or `CreateAuthorizedFactoryWithRecordComputation()` for the host |

Every call returns a new `HttpClient`, so default headers and disposal affect only that client. The hosts themselves are shared: only the fixture disposes them, and no test may dispose or reconfigure one.

A test needs a host of its own when it changes configuration or services, or when what the host keeps in memory, such as rate limiter counts, must start empty:

- For the production rate limits or an unreachable database, call one of the `CreateOwnHostClientWith…` methods. Each call starts a host, which the fixture disposes.
- For anything else, such as a clock, an interceptor or a log provider, build one with `WithWebHostBuilder` on `Factory` or on `CreateAuthorizedFactoryWithRecordComputation()`, and dispose it in the test.

## SQL logging

The integration tests do not log SQL. To see it, set `Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command` to `Information` in `IntegrationTestFactory.ConfigureWebHost`, or with `builder.UseSetting` in a factory made with `WithWebHostBuilder` for one test.

## Test data seeding

Create test data through HTTP endpoints, not raw SQL. Tests should drive the real API workflow. Seed a ban through `POST /athletes/{slug}/bans` (`BanSeeding.AddBanAsync`), and a record standard through `PUT /records/standards` (`StandardSeeding.SaveStandardAsync`). SQL is acceptable only for fields that have no write endpoint (`Meets.ShowBodyWeight`, which only old meets with unknown body weights have off; deleting an athlete's `ClubHistory` rows, because `POST /athletes` requires a club and only athletes registered before that rule have none; clearing `Athletes.DateOfBirth`, because the API requires a date of birth and only athletes registered before that rule have none; setting `ClubHistory.IsEstimated`, which only the `AddClubHistory` migration sets; record past or future entries through `POST /athletes/{slug}/clubhistory`; setting a plain-text or blank `Users.Password`, which no endpoint can store; and setting `Meets.AgeGroups` so that it no longer covers a stored registration or participation, which `PUT /meets/{slug}` refuses and only a save racing the change leaves; setting `Participations.TeamPoints` at a meet with `CalculatePlaces = false`, which only old results have; adding `Eras` and `EraWeightCategories`, which no endpoint writes; inserting a record standard of 0 kg or less, one that credits a lifter, one with a chosen date, or several in one slot, which `PUT /records/standards` cannot store; and inserting a ban with a date outside the range the endpoint allows, or one that must not yet have recomputed any results). TeamPoints is a computed field derived from meet placements — use the computation endpoint when available. When adding or updating an endpoint that makes a previously SQL-only field settable through the API, migrate any remaining test SQL for that field to use the endpoint, and update this section to reflect the current state (see #433).

### Seeding recipe

1. `POST /athletes` — create athletes, track slugs for cleanup
2. `POST /meets` — create meets, extract slug from `Location` header, track slugs for cleanup
3. `GET /meets/{slug}` — read back `MeetId` (needed for participant/attempt endpoints)
4. `POST /meets/{meetId}/participants` — add participant, read `ParticipationId` from response, track `(MeetId, ParticipationId)` tuples for cleanup
5. `PUT /meets/{meetId}/participants/{participationId}/attempts/{discipline}/{round}` — record attempts (Squat=0, Bench=1, Deadlift=2)
6. `await _channel.WaitUntilDrainedAsync(...)` — wait for async record computation to finish after each participant's attempts

Total, Wilks, and IpfPoints are **computed side effects** of recording attempts — never set them via SQL.

### Cleanup recipe (DisposeAsync)

Clean up in reverse FK order using endpoints:

1. `DELETE /meets/{meetId}/participants/{participationId}` — cascades to records, attempts, and participation
2. `DELETE /meets/{slug}` — delete meets
3. `DELETE /athletes/{slug}` — delete athletes

Use tracked lists (`_participations`, `_meetSlugs`, `_athleteSlugs`) populated during setup. No SQL cleanup needed.

### Reference implementation

`GetRecordsTests.cs` is the canonical example of a fully migrated test — use it as the pattern for all remaining migrations.

## Component tests

How a test waits depends on what it waits for:

- Something on the page: `cut.WaitForAssertion`, or `cut.WaitForAssertionAsync` in an async test.
- Anything else, such as sent requests, script calls, the address or a counter in a fake: `Eventually.Assert`, or `Eventually.AssertAsync` in an async test.

bUnit's `WaitForAssertion` checks once and then again only when the component renders. A request or a script call that comes after the last render is never looked for again, so the test fails. `Eventually` polls for up to 5 seconds and retries after any exception, such as a list that changes while it is read.

`Eventually` can return before the page has handled the answer. Before a test reads or clicks something that appears only then, it waits for that element with `cut.WaitForAssertion`.

`Input`, `Change` and `Click` only queue the event when the renderer is still busy, as it can be right after a stream message or an answer appears on the page. An element found before the queued event has rendered is out of date, and a click on it is lost. In that place, await `InputAsync`, `ChangeAsync` or `ClickAsync` before finding the next element.

## E2E tests

The tests in `tests/KRAFT.Results.Web.E2ETests` drive the running app in Chromium with Playwright.

The app prerenders every page and answers clicks and keys a moment later, when the browser's circuit has connected. It then marks itself with an element matching `[data-interactive]`: the top bar, or on the venue's displays a hidden element. Prerendered and static pages, such as `/Error`, have no mark.

- A test opens a page only through `InteractivePage.OpenInteractiveAsync`, and reloads it only through `InteractivePage.ReloadInteractiveAsync`. Both wait for the mark, so a test acts once and does not retry. Only tests of the state before or without the mark call Playwright's own navigation.
- The mark says that the page answers, not that its data has loaded. A test still waits for the element it uses.
- After an in-app navigation the mark is already there, so a test waits for an element of the new page.
- A test creates a club only through `TestClubs.CreateAsync`, because a club's short name is three characters and unique.

## Shell script tests

The tests for the shell scripts in the repository root are in `tests/scripts`. Run them with `bash tests/scripts/run.sh`. They need bash, git and the standard Debian or Ubuntu tools, and neither Docker nor the network. In CI they are the `scripts` job.

- `run.sh` runs every function named `test_*` in every `*.test.sh` file, each in its own bash process with `set -e`. It prints each result and exits non-zero when a test fails or there are none.
- `helpers.sh` has the assertions and the shared setup. `create_temp_dir` makes a temporary folder that is removed after the test, and `isolate_git` keeps the machine's git settings out. A test writes nothing outside that folder.
- `deploy.test.sh` commits the checkout's own `deploy.sh`, uncommitted changes included, to a local bare repository and runs it in a clone of that.
- `restore-db.test.sh` runs the checkout's own `restore-db.sh` with a `.bak` file as the dump. Where the script needs a terminal, it runs under `script -qec '<command>' /dev/null` (package `bsdutils`), and the text to type is piped to `script`.

### Stubs

`install_stubs docker curl` copies `stubs/docker.sh` and `stubs/curl.sh` to a folder that is first on `PATH`, without the `.sh`. Every stub adds its name and arguments as one line to `$STUB_STATE/calls`, which `stub_calls curl` reads back. Files in `$STUB_STATE` decide what a stub answers:

- `check-runs-<sha>`: what `curl` prints for the check runs of that commit. `answer_build_check <sha> <name>` copies it from `check-runs/<name>.json`, which holds answers captured from GitHub.
- `curl-failure`: the exit status and error text `curl` fails with.
- `during-curl`: commands to run while `curl` is called, for something that changes during the call.
- `platform-running`: when it exists, `docker exec` answers that a platform is running at a meet.
- `health-before-build`, `health-after-deploy`, `health-after-rollback`: the health `docker inspect` answers for `kraft-api` in that phase, `healthy` without the file. The phase follows from the `docker-compose up` calls recorded so far, so call `forget_stub_calls` between two deploys in one test.
- `health-before-build-kraft-web`, `health-after-deploy-kraft-web`, `health-after-rollback-kraft-web`: the same for `kraft-web`, also `healthy` without the file. For a container without a health check, write the status Docker would print instead, such as `running`, `restarting` or `exited`.
- `health-log-<container>`: the health check results `docker inspect` lists for that container, one per line with the newest last, none without the file.
- `during-sleep`: commands to run while `sleep` is called, for something that changes between two polls. The stub does not wait.
- `missing-<container>`: when it exists, `docker inspect` answers that there is no such container. A container that exists has the image id `sha256:running-<container>` and the Compose tag `host_api` or `host_web`.
- `tag-failure`: the image name that `docker tag` fails to create.
- `build-failure`, `up-failure`, `rollback-up-failure`: when it exists, that `docker-compose` call fails. The rollback's `up` is the one with `--no-build`.
- `during-up`: commands to run while `docker-compose up` is called.
- `context-endpoint`: what `docker context inspect` answers while `DOCKER_HOST` is unset, `unix:///var/run/docker.sock` without the file. A set `DOCKER_HOST` is answered as it is.
- `context-inspect-failure`: when it exists, `docker context inspect` fails.
- `running-<container>`: the running state `docker inspect` answers, `true` without the file.

`docker exec` in `kraft-sql` always succeeds. `docker port` and `docker inspect` answer a fixed port and IP address, and `dotnet` and `ssh` only record their calls.

`docker-compose -f <file>` copies the file to `$STUB_STATE/rollback-compose-file`, because `deploy.sh` removes it afterwards.

`uninstall_command curl` takes a command off `PATH`, to test a machine without it. A new stub is a file in `stubs/` that sources `$STUB_STATE/record.sh`.
