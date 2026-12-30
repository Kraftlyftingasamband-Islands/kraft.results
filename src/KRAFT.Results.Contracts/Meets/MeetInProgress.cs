namespace KRAFT.Results.Contracts.Meets;

// A meet that needs work now, on the front page's "Mót í vinnslu" (DOMAIN.md § Meets in progress). EndDate is null
// for a one-day meet; Platforms holds the "Pallur" numbers of a domestic meet held today and is empty otherwise.
// ShowsRacks is true for such a meet when it contests the squat or the bench press.
public sealed record class MeetInProgress(
    string Slug,
    string Title,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool IsInternational,
    MeetProgress Status,
    IReadOnlyList<int> Platforms,
    bool ShowsRacks);
