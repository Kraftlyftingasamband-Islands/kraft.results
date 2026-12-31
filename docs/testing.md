# Testing

**xUnit 3 + Shouldly + Testcontainers.MsSql**. Integration tests only — they hit a real SQL Server container.

- `DatabaseFixture` — spins up SQL Server, runs migrations, seeds immutable infrastructure (countries, eras, weight/age categories, users/roles)
- `IntegrationTestFactory` — `WebApplicationFactory<Program>` with test DB
- `Builders/` — builder pattern for commands (e.g. `CreateAthleteCommandBuilder`)

The integration tests do not log SQL. To see it, set `Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command` to `Information` in `IntegrationTestFactory.ConfigureWebHost`, or with `builder.UseSetting` in a factory made with `WithWebHostBuilder` for one test.

## Test data seeding

Create test data through HTTP endpoints, not raw SQL. Tests should drive the real API workflow. SQL is acceptable only for fields that have no write endpoint (Bans; `Meets.ShowBodyWeight`, which only old meets with unknown body weights have off; deleting an athlete's `ClubHistory` rows, because `POST /athletes` requires a club and only athletes registered before that rule have none; clearing `Athletes.DateOfBirth`, because the API requires a date of birth and only athletes registered before that rule have none; setting `ClubHistory.IsEstimated`, which only the `AddClubHistory` migration sets; record past or future entries through `POST /athletes/{slug}/clubhistory`; setting a plain-text or blank `Users.Password`, which no endpoint can store; and setting `Meets.AgeGroups` so that it no longer covers a stored registration or participation, which `PUT /meets/{slug}` refuses and only a save racing the change leaves; and setting `Participations.TeamPoints` at a meet with `CalculatePlaces = false`, which only old results have). TeamPoints is a computed field derived from meet placements — use the computation endpoint when available. When adding or updating an endpoint that makes a previously SQL-only field settable through the API, migrate any remaining test SQL for that field to use the endpoint, and update this section to reflect the current state (see #433).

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
