namespace KRAFT.Results.WebApi.Features.TeamCompetition;

// IsSelectable: the meet has PublishedResults and actual results (DOMAIN.md § Standings after a meet).
internal sealed record RaceMeet(int MeetId, string Slug, string Title, DateOnly StartDate, bool IsSelectable);
