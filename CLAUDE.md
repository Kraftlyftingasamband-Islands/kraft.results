# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

KRAFT.Results is a rewrite of [results.kraft.is](https://results.kraft.is) — a powerlifting competition results management system for the Icelandic Powerlifting Federation. The original source (ASP.NET MVC 5 / .NET Framework 4.6.2 / LINQ to SQL) is at `C:\Users\kar\Downloads\Results.Kraft.Is`. **Note:** The old codebase may not be up to date with what is running in production. The live site at results.kraft.is is the source of truth — our code should always produce the same values as the live site, given that the local database is an up-to-date copy of the production database. Use the old source for reference only; always verify against the live site. **Exception:** the squat and deadlift rankings score the lift's share of the total's IPF points instead of listing totals as the live site does (`DOMAIN.md` § Rankings).

## Commands

```bash
# Build
dotnet build

# Test (requires Docker for SQL Server Testcontainers)
dotnet test

# Run locally (starts SQL Server container, migrates DB, seeds data)
dotnet run --project src/KRAFT.Results.AppHost

# Render the meet page for screenshots without Docker (stub API + styled Web host)
# See docs/visual-review.md

# Run single test (repo uses xunit under Microsoft.Testing.Platform — VSTest --filter syntax does not apply)
dotnet test tests/KRAFT.Results.WebApi.IntegrationTests/KRAFT.Results.WebApi.IntegrationTests.csproj -- --filter-method "*CreateAthleteTests.ReturnsCreated_WhenSuccessful"

# Add EF migration
dotnet ef migrations add {MigrationName} --project src/KRAFT.Results.WebApi
```

## Architecture

**.NET 10 / .NET Aspire** solution with these projects:

| Project | Role |
|---------|------|
| `AppHost` | Aspire orchestrator — SQL Server container, service wiring |
| `WebApi` | ASP.NET Core Minimal API backend |
| `Web` | Blazor Server host |
| `Web.Client` | Blazor WebAssembly components |
| `Contracts` | Shared DTOs (sealed records) between API and clients |
| `ServiceDefaults` | OpenTelemetry, health checks, resilience defaults |

### Feature-Sliced Design (WebApi)

Each domain feature is self-contained under `Features/{Feature}/`:

```
Features/Athletes/
├── Athlete.cs                  # Entity with static Create() factory
├── AthleteConfiguration.cs     # IEntityTypeConfiguration<T>
├── AthleteEndpoints.cs         # Route group registration
├── AthleteServices.cs          # DI extension method
├── AthleteErrors.cs            # Static error definitions
├── Create/
│   ├── CreateAthleteEndpoint.cs
│   └── CreateAthleteHandler.cs # Returns Result<T>
├── Get/
└── GetDetails/
```

Registration flows through `FeatureServices.cs` → `builder.Services.AddFeatures()` and `FeatureEndpoints.cs` → `app.MapFeatures()`.

### Key Patterns

- **Result pattern** (`Abstractions/Result.cs`): All handlers return `Result<T>`. Endpoints call `result.Match()` to map to HTTP responses.
- **Value objects** (`ValueObjects/`): `Gender`, `Slug`, `Email`, `Password`, `IpfPoints` — each with validation via `ValueObject<T>` base.
- **Entity factories**: Entities have private constructors and `internal static Result<T> Create(...)` methods.
- **Error definitions**: `{Entity}Errors` static classes with factory methods returning `Error` records.
- **Auditing**: Entities carry `CreatedOn`, `CreatedBy`, `ModifiedOn`, `ModifiedBy`.

### Database

SQL Server 2022 via EF Core 10. Connection string name: `kraft-db`. Fluent API configuration only (no data annotations). To populate with production data, see `README.md`.

### Auth

JWT Bearer tokens. `TokenProvider` generates tokens, `IHttpContextService` extracts claims. Protected endpoints use `.RequireAuthorization()`. Tests use `TestAuthHandler` for mock auth.

## Testing

**xUnit 3 + Shouldly + Testcontainers.MsSql**. Integration tests only — they hit a real SQL Server container.

- `DatabaseFixture` — spins up SQL Server, runs migrations, seeds immutable infrastructure (countries, eras, weight/age categories, users/roles)
- `IntegrationTestFactory` — `WebApplicationFactory<Program>` with test DB
- `Builders/` — builder pattern for commands (e.g. `CreateAthleteCommandBuilder`)

### Test data seeding

Create test data through HTTP endpoints, not raw SQL. Tests should drive the real API workflow. SQL is acceptable only for fields that have no write endpoint (Bans; `Meets.ShowBodyWeight`, which only old meets with unknown body weights have off; deleting an athlete's `ClubHistory` rows, because `POST /athletes` requires a club and only athletes registered before that rule have none; clearing `Athletes.DateOfBirth`, because the API requires a date of birth and only athletes registered before that rule have none; setting `ClubHistory.IsEstimated`, which only the `AddClubHistory` migration sets; record past or future entries through `POST /athletes/{slug}/clubhistory`; setting a plain-text or blank `Users.Password`, which no endpoint can store; and setting `Meets.AgeGroups` so that it no longer covers a stored registration or participation, which `PUT /meets/{slug}` refuses and only a save racing the change leaves) and for Place when the meet has `CalculatePlaces = false` (otherwise places are calculated in GET endpoints). TeamPoints is a computed field derived from meet placements — use the computation endpoint when available. When adding or updating an endpoint that makes a previously SQL-only field settable through the API, migrate any remaining test SQL for that field to use the endpoint, and update this section to reflect the current state (see #433).

#### Seeding recipe

1. `POST /athletes` — create athletes, track slugs for cleanup
2. `POST /meets` — create meets, extract slug from `Location` header, track slugs for cleanup
3. `GET /meets/{slug}` — read back `MeetId` (needed for participant/attempt endpoints)
4. `POST /meets/{meetId}/participants` — add participant, read `ParticipationId` from response, track `(MeetId, ParticipationId)` tuples for cleanup
5. `PUT /meets/{meetId}/participants/{participationId}/attempts/{discipline}/{round}` — record attempts (Squat=0, Bench=1, Deadlift=2)
6. `await _channel.WaitUntilDrainedAsync(...)` — wait for async record computation to finish after each participant's attempts

Total, Wilks, and IpfPoints are **computed side effects** of recording attempts — never set them via SQL.

#### Cleanup recipe (DisposeAsync)

Clean up in reverse FK order using endpoints:

1. `DELETE /meets/{meetId}/participants/{participationId}` — cascades to records, attempts, and participation
2. `DELETE /meets/{slug}` — delete meets
3. `DELETE /athletes/{slug}` — delete athletes

Use tracked lists (`_participations`, `_meetSlugs`, `_athleteSlugs`) populated during setup. No SQL cleanup needed.

#### Reference implementation

`GetRecordsTests.cs` is the canonical example of a fully migrated test — use it as the pattern for all remaining migrations.

## Formatting

All UI date/number formatting routes through the `DisplayFormat` static helper in `Web.Client` root — never use inline `InvariantCulture` or ad-hoc format strings at render sites.

- **Lifted weights** (attempts, records, totals) — one decimal, comma separator, no thousands grouping (`220,5`).
- **Bodyweight and IPF points** — two decimals, comma separator (`82,50`).
- **Full dates** — always render as `dd.MM.yyyy` (e.g. `15.03.2024`) via `DisplayFormat.Date`. `DisplayFormat` is the single sanctioned owner of date format strings. The only permitted date variants outside `DisplayFormat.Date` are month-granularity labels: `MMM yyyy` (e.g. `mar. 2024`) and `MMMM` (e.g. `Janúar`, capitalized), plus the day-plus-month tile label from `DisplayFormat.DayMonth` (a day with no leading zero over the abbreviated month, e.g. `23` / `jan.`), and the meet-list row labels: `d.` (e.g. `23.`) from `DisplayFormat.DayOfMonth`, `ddd` (e.g. `lau.`) from `DisplayFormat.WeekdayShort` (also before the full date where a meet of more than one day names a session's day, `lau. 24.04.2027`, from `DisplayFormat.WeekdayAndDate`) and `d. MMM` (e.g. `14. feb.`) from `DisplayFormat.DayMonthShort`, the current year's today line `d. MMMM` (e.g. `21. desember`) from `DisplayFormat.DayMonthLong`, and the overview's month heading `MMMM yyyy` (e.g. `Janúar 2027`, capitalized) from `DisplayFormat.MonthNameYear`, and the 24-hour clock time `HH:mm` (e.g. `14:05`) from `DisplayFormat.Time` — all still routed through `DisplayFormat`. Per-context full-date variants (e.g. the former `dd. MMM yyyy` style used by `MeetCardDate`) are no longer permitted. The convention-scan test `DateFormatConventionTests` in `Web.Client.Tests` mechanically enforces this: it fails when any date-pattern format string appears outside `DisplayFormat.cs`. The only ISO allowlist exceptions are machine-readable sites noted below.
- **Numeric inputs** — accept both `,` and `.` via `DisplayFormat.TryParseWeight`; display always renders the comma form. Attempt fields on the results entry page and the operator screen's weight fields (the open table field, the next-weight field, and the attempt and opener fields of the "Breyta" dialog) use `DisplayFormat.AttemptWeight` (one or two decimals, as stored), so editing never rounds a saved weight.
- **Machine-readable attributes** (`datetime="yyyy-MM-dd"`, date-input `max`) stay ISO 8601 and are exempt from `DisplayFormat` routing; the date tile's `datetime` value comes from `DisplayFormat.IsoDate`, so it needs no allowlist entry — these are the allowlisted sites in `DateFormatConventionTests` (`AthleteForm.razor` max attribute, `Features/Meets/Components/Entry/AddParticipantForm.razor` query string).
- **Culture pinning** — both hosts pin is-IS: `Web/Program.cs` and `Web.Client/Program.cs` set `CultureInfo.DefaultThreadCurrentCulture` and `CultureInfo.DefaultThreadCurrentUICulture` to `new CultureInfo("is-IS")`. bUnit tests pin is-IS via `TestCulture.cs`.
- **Deliberate deviation from results.kraft.is** — the live site (source of truth for *values*) renders two decimals for all weights (`125,00`) and hyphenated dates (`01-02-2025`). We intentionally deviate in *presentation only*: one decimal for lifted weights and `dd.MM.yyyy` dates. Values still match the live site.

## Code Style

Key `.editorconfig` rules (warnings are errors in build):
- **No `var`** — explicit types enforced (`csharp_style_var_*: error`)
- **Private fields**: `_camelCase`; static private: `s_camelCase`
- **File-scoped namespaces**
- **Braces required** on all blocks
- Centralized package versions in `Directory.Packages.props`
