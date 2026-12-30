# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Before changing code, read `docs/README.md` and open each document that covers your change.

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
