# Record eras

When the weight classes change, a new record era starts. It is added by a migration that calls `StartNewEra` (`src/KRAFT.Results.WebApi/Features/Eras/EraMigrationExtensions.cs`). The deploy applies it, and `restore-db.sh` applies it again over restored data.

## Steps

1. Create an empty migration:

   ```bash
   dotnet ef migrations add StartEra2028 --project src/KRAFT.Results.WebApi
   ```

2. Call the helper in `Up` with every weight class of the new era, both those that continue and those that are new ([example](#example)). Leave `Down` empty.
3. Write a test of the migration ([test](#test)).
4. Release it before registration opens for the first meet in the new era. Registrations and results that are already entered keep the classes they have, and nothing moves them to the new ones.

No further step is needed after the release: the API rebuilds all records when it starts.

The records of the new era start empty. A global admin enters its record standards on the standards page, `/records/{gender}/{ageCategory}/standards?equipmentType={type}&era={slug}`. The era can be opened by its slug in the address before it starts, so they can be entered ahead of time.

## Example

The titles, dates and classes are made up.

```csharp
using System;

using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KRAFT.Results.WebApi.Migrations
{
    /// <inheritdoc />
    public partial class StartEra2028 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.StartNewEra(
                new NewEra("ÍSÍ (2028)", "isi-2028", startDate: new DateOnly(2028, 1, 1), endDate: new DateOnly(2099, 12, 31)),
                [
                    new NewWeightClass(Gender.Female, "63", "63-f", lowerLimit: 57.01m, upperLimit: 63m, juniorsOnly: false),
                    new NewWeightClass(Gender.Female, "69", "69-f", lowerLimit: 63.01m, upperLimit: 69m, juniorsOnly: false),
                    new NewWeightClass(Gender.Male, "83", "83-m", lowerLimit: 74.01m, upperLimit: 83m, juniorsOnly: false),
                    new NewWeightClass(Gender.Male, "94", "94-m", lowerLimit: 83.01m, upperLimit: 94m, juniorsOnly: false),
                ],
                replacedEraTitle: "ÍSÍ (2011–2027)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No-op: records of the new era may refer to it. A mistake is corrected by a new migration.
        }
    }
}
```

- `replacedEraTitle` is a new title for the era that ends. Leave it out to keep the title.
- An existing class is reused when its gender, limits and juniors flag are the same, and keeps its stored title and slug. Copy the limits from the `WeightCategories` table of a restored database, because any difference adds a class. The heaviest class has an upper limit there too.
- A class that is not in the list is not in the new era.

## What the helper changes

- The era that contains the new start date ends the day before it, and so do its class links. A link that ended earlier keeps its date. The era's slug stays, so links to its records keep working.
- The new era is added with one link per listed class, from its start date to its end date. Listed classes that do not exist are added.

Wrong input, such as an upper limit that is not above the lower one or the same class twice, throws an `ArgumentException` before any SQL is made.

The migration stops with a message, and changes nothing, when:

- no era, or more than one, contains the new start date
- an era already starts on the new start date, or a later one starts no later than the day the new era ends
- the new era's slug is taken, or the slug of a class that has to be added is taken

A migration that stops also stops the API from starting, so the test must use the eras and classes of production.

On a database without any era, such as a new test or local database, the helper does nothing.

## Test

Follow `tests/KRAFT.Results.WebApi.IntegrationTests/Features/Meets/AddMeetIsInternationalMigrationTests.cs` and [`testing.md`](testing.md) § Test databases:

1. Create an empty database and migrate it to the migration before the new one.
2. Insert the era that is replaced, its weight classes and its class links, as they are in production. Without the era the migration does nothing and the test proves nothing.
3. Apply the new migration.
4. Check the end date of the old era, and the classes linked to each era.
