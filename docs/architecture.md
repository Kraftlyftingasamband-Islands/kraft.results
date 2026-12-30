# Architecture

**.NET 10 / .NET Aspire** solution with these projects:

| Project | Role |
|---------|------|
| `AppHost` | Aspire orchestrator — SQL Server container, service wiring |
| `WebApi` | ASP.NET Core Minimal API backend |
| `Web` | Blazor Server host |
| `Web.Client` | Blazor WebAssembly components |
| `Contracts` | Shared DTOs (sealed records) between API and clients |
| `ServiceDefaults` | OpenTelemetry, health checks, resilience defaults |

## Feature-Sliced Design (WebApi)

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

## Key Patterns

- **Result pattern** (`Abstractions/Result.cs`): All handlers return `Result<T>`. Endpoints call `result.Match()` to map to HTTP responses.
- **Value objects** (`ValueObjects/`): `Gender`, `Slug`, `Email`, `Password`, `IpfPoints` — each with validation via `ValueObject<T>` base.
- **Entity factories**: Entities have private constructors and `internal static Result<T> Create(...)` methods.
- **Error definitions**: `{Entity}Errors` static classes with factory methods returning `Error` records.
- **Auditing**: Entities carry `CreatedOn`, `CreatedBy`, `ModifiedOn`, `ModifiedBy`.

## Database

SQL Server 2022 via EF Core 10. Connection string name: `kraft-db`. Fluent API configuration only (no data annotations). To populate with production data, see [`README.md`](../README.md).

## Auth

JWT Bearer tokens. `TokenProvider` generates tokens, `IHttpContextService` extracts claims. Protected endpoints use `.RequireAuthorization()`. Tests use `TestAuthHandler` for mock auth.
