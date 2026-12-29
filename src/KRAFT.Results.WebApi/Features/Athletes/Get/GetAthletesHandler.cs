using System.Globalization;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Get;

internal sealed class GetAthletesHandler
{
    private static readonly CultureInfo Icelandic = CultureInfo.GetCultureInfo("is-IS");
    private static readonly StringComparer NameComparer = StringComparer.Create(Icelandic, ignoreCase: false);

    private readonly ResultsDbContext _dbContext;

    public GetAthletesHandler(ResultsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<IReadOnlyList<AthleteSummary>>> Handle(string? search, DateOnly? meetDate, string? meetSlug, string? letter, CancellationToken cancellationToken)
    {
        MeetAgeGroups? ageGroups = null;

        if (meetSlug is not null)
        {
            MeetRow? meet = await _dbContext.Set<Meet>()
                .Where(m => m.Slug == meetSlug)
                .Select(m => new MeetRow(m.StartDate, m.AgeGroups))
                .FirstOrDefaultAsync(cancellationToken);

            if (meet is null)
            {
                return new Result<IReadOnlyList<AthleteSummary>>(MeetErrors.MeetNotFound);
            }

            meetDate = DateOnly.FromDateTime(meet.StartDate);
            ageGroups = meet.AgeGroups;
        }

        DateTime today = DateTime.UtcNow.Date;
        DateOnly day = DateOnly.FromDateTime(today);

        HashSet<int> activeIds = (await _dbContext.Set<Athlete>()
            .WithCurrentClub(day)
            .Where(ActiveAthleteRule.On(today))
            .Select(x => x.Athlete.AthleteId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        List<AthleteRow> rows = await _dbContext.Set<Athlete>()
            .WithCurrentClub(meetDate ?? day)
            .Select(x => new AthleteRow(
                x.Athlete.AthleteId,
                x.Athlete.Slug,
                x.Athlete.Firstname + " " + x.Athlete.Lastname,
                x.Athlete.DateOfBirth != null && x.Athlete.DateOfBirth.Value.Year > 1 ? (int?)x.Athlete.DateOfBirth.Value.Year : null,
                x.Athlete.DateOfBirth != null && x.Athlete.DateOfBirth.Value.Year > 1 ? x.Athlete.DateOfBirth : null,
                x.Athlete.Gender == "f" ? "f" : "m",
                x.Athlete.Participations.Count,
                x.Club != null ? x.Club.Title : null))
            .ToListAsync(cancellationToken);

        IEnumerable<AthleteRow> matching = rows
            .Select(x => x with { Name = AthleteNameSearch.CollapseWhitespace(x.Name) });

        string[] words = AthleteNameSearch.Fold(search ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
        {
            matching = matching.Where(x =>
            {
                string folded = AthleteNameSearch.Fold(x.Name);
                return words.All(w => folded.Contains(w, StringComparison.Ordinal));
            });
        }

        if (letter is not null)
        {
            string initial = Icelandic.TextInfo.ToUpper(letter);
            matching = matching.Where(x => AthleteNameSearch.Initial(x.Name) == initial);
        }

        List<AthleteSummary> athletes = matching
            .OrderBy(x => x.Name, NameComparer)
            .ThenBy(x => x.DateOfBirth)
            .ThenBy(x => x.Slug ?? string.Empty, StringComparer.Ordinal)
            .Select(x => new AthleteSummary(
                x.Slug,
                x.Name,
                x.YearOfBirth,
                x.Gender,
                ResolveEligibleSlugs(x.DateOfBirth, meetDate, ageGroups),
                x.ParticipationCount,
                x.Club,
                activeIds.Contains(x.AthleteId)))
            .ToList();

        return new Result<IReadOnlyList<AthleteSummary>>(athletes);
    }

    private static IReadOnlyList<string> ResolveEligibleSlugs(DateOnly? dateOfBirth, DateOnly? meetDate, MeetAgeGroups? ageGroups)
    {
        if (!meetDate.HasValue)
        {
            return ["open"];
        }

        return ageGroups.HasValue
            ? AgeCategory.ResolveAllowedSlugs(dateOfBirth, meetDate.Value, ageGroups.Value)
            : AgeCategory.ResolveEligibleSlugs(dateOfBirth, meetDate.Value);
    }

    private sealed record MeetRow(DateTime StartDate, MeetAgeGroups AgeGroups);

    private sealed record AthleteRow(int AthleteId, string? Slug, string Name, int? YearOfBirth, DateOnly? DateOfBirth, string Gender, int ParticipationCount, string? Club);
}
