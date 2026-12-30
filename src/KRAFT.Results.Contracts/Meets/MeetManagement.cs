namespace KRAFT.Results.Contracts.Meets;

// The meet bar's links the caller may follow today (DOMAIN.md § Meet bar). ShowsPreparation covers both
// "Holl og tímar" and "Vigtun", ShowsRacks "Statíf"; Platforms holds the numbers of the "Pallur" links and is empty
// outside the meet days.
public sealed record class MeetManagement(
    bool ShowsRegistrations,
    bool ShowsPreparation,
    bool ShowsRacks,
    IReadOnlyList<int> Platforms,
    bool ShowsResultsEntry,
    bool ShowsEdit);
