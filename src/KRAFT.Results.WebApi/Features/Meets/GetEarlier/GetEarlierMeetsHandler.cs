using System.Globalization;
using System.Text.RegularExpressions;

using KRAFT.Results.Contracts.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetEarlier;

internal sealed partial class GetEarlierMeetsHandler(ResultsDbContext dbContext)
{
    private static readonly StringComparer SameTitle =
        StringComparer.Create(CultureInfo.GetCultureInfo("is-IS"), CompareOptions.IgnoreCase);

    public async Task<IReadOnlyList<EarlierMeet>> Handle(CancellationToken cancellationToken)
    {
        // Every stored meet counts, hidden, unpublished and upcoming ones included.
        List<StoredMeet> meets = await dbContext.Set<Meet>()
            .AsNoTracking()
            .Select(m => new StoredMeet(
                m.MeetId,
                m.Title,
                m.StartDate,
                m.Category,
                m.ResultModeId,
                m.IsRaw,
                m.IsInternational,
                m.IsChampionship,
                m.CalcPlaces,
                m.RecordsPossible,
                m.IsInTeamCompetition,
                m.ShowTeamPoints))
            .ToListAsync(cancellationToken);

        return meets
            .OrderByDescending(m => m.StartDate)
            .ThenByDescending(m => m.MeetId)
            .DistinctBy(m => NormalizeTitle(m.Title), SameTitle)
            .Select(m => new EarlierMeet(
                m.Title,
                DateOnly.FromDateTime(m.StartDate),
                (int)m.Category,
                m.ResultModeId,
                m.IsRaw,
                m.IsInternational,
                m.IsChampionship,
                m.CalcPlaces,
                m.RecordsPossible,
                m.IsInTeamCompetition,
                m.ShowTeamPoints))
            .ToList();
    }

    private static string NormalizeTitle(string title) => Whitespace().Replace(title.Trim(), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private sealed record StoredMeet(
        int MeetId,
        string Title,
        DateTime StartDate,
        MeetCategory Category,
        int ResultModeId,
        bool IsRaw,
        bool IsInternational,
        bool IsChampionship,
        bool CalcPlaces,
        bool RecordsPossible,
        bool IsInTeamCompetition,
        bool ShowTeamPoints);
}
