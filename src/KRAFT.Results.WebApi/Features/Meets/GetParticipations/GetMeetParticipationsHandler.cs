using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetParticipations;

internal sealed class GetMeetParticipationsHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<List<MeetParticipation>> Handle(string slug, CancellationToken cancellationToken)
    {
        Meet? meet = await dbContext.Set<Meet>()
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Slug == slug, cancellationToken);

        bool isAdmin = httpContextService.IsInRole("Admin");

        if (meet is null || meet.WithholdsResultsFrom(isAdmin, DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)))
        {
            return [];
        }

        var rows = await dbContext.Set<Meet>()
            .Where(m => m.Slug == slug)
            .SelectMany(m => m.Participations.Select(p => new
            {
                p.ParticipationId,
                p.MeetId,
                p.Place,
                p.LotNo,
                p.AgeCategoryId,
                p.WeightCategoryId,
                Athlete = p.Athlete.Firstname + " " + p.Athlete.Lastname,
                AthleteSlug = p.Athlete.Slug,
                p.Athlete.Gender,
                AthleteDoB = p.Athlete.DateOfBirth,
                YearOfBirth = p.Athlete.DateOfBirth != null ? p.Athlete.DateOfBirth.Value.Year : 0,
                HasAgeCategory = p.AgeCategory != null && p.AgeCategory.TitleShort != null,
                AgeCategorySlug = p.AgeCategory != null && p.AgeCategory.TitleShort != null ? p.AgeCategory.Slug : null,
                WeightCategoryMaxWeight = p.WeightCategory.MaxWeight,
                WeightCategory = p.WeightCategory != null ? p.WeightCategory.Title : string.Empty,
                Club = p.Club != null ? p.Club.TitleShort : string.Empty,
                ClubSlug = p.Club != null ? p.Club.Slug : string.Empty,
                p.ClubId,
                ClubLogoImageFilename = p.Club != null ? p.Club.LogoImageFilename : null,
                p.Athlete.Country,
                Weight = p.Weight.Value,
                p.Total,
                p.Benchpress,
                IsRaw = m.IsRaw,
                m.Category,
                p.Disqualified,
                BannedOnMeetDate = p.Athlete.Bans.Any(b => b.FromDate.Date <= m.StartDate.Date && b.ToDate.Date >= m.StartDate.Date),
                GenderDisplay = p.Athlete.Gender == "f" ? "Konur" : "Karlar",
                RegisteredWeightCategory = dbContext.Set<Nomination>()
                        .Where(NominationQueries.IsRegistration)
                    .Where(n => n.ParticipationId == p.ParticipationId)
                    .Join(dbContext.Set<WeightCategory>(), n => n.WeightCategoryId, w => w.WeightCategoryId, (n, w) => w.Title)
                    .FirstOrDefault(),

                p.LiftingGroupId,

                // Every round counts in these two, unlike Attempts below: a good 4th attempt can set a lift record.
                HasAttempt = p.Attempts.Count != 0,
                HasRecord = p.Attempts.Any(a => a.Records.AsQueryable().Any(MeetRecordFilter.SetAtMeet)),
                Attempts = p.Attempts
                    .Where(a => a.Round < 4)
                    .Select(a => new
                    {
                        a.Discipline,
                        a.Round,
                        a.Weight,
                        a.Good,
                        a.JudgedAt,
                        Records = a.Records.AsQueryable()
                            .Where(MeetRecordFilter.SetAtMeet)
                            .Select(MeetAttemptRecords.ToRow)
                            .ToList(),
                    }),
            }))
            .ToListAsync(cancellationToken);

        Dictionary<int, int> pointsRanks = rows
            .Where(r => !r.Disqualified && r.Total > 0)
            .Select(r => (r.ParticipationId, r.Gender, r.Weight, Points: IpfPoints.ForParticipation(
                r.Disqualified, r.Category, r.IsRaw, r.Gender, r.Weight, r.Total, r.Benchpress).Value))
            .GroupBy(r => r.Gender)
            .SelectMany(g => g
                .OrderByPointsRank(r => r.Points, r => r.Weight, r => r.ParticipationId)
                .Select((r, index) => (r.ParticipationId, Rank: index + 1)))
            .ToDictionary(r => r.ParticipationId, r => r.Rank);

        // At meets with open and age classes the stored place is the open-class place; the place within
        // each age class follows from the totals in the order automatic ranking uses. Without automatic
        // places the lifters here may not be the whole field, so their totals cannot give a place.
        Dictionary<int, int> ageCategoryPlaces = meet.ResultModeId != (int)ResultMode.AgeCategoriesAndOpen || !meet.CalcPlaces
            ? []
            : rows
                .Where(r => !r.Disqualified && r.Total > 0)
                .GroupBy(r => (r.Gender, r.WeightCategoryId, r.AgeCategoryId))
                .SelectMany(g => g
                    .OrderByPlace(
                        r => r.Total,
                        r => r.Weight,
                        r => r.LotNo,
                        r => PlaceOrder.TotalCompletedAt(
                            r.Category.GetDisciplines(),
                            r.Attempts.Select(a => (a.Discipline, a.Round, a.Weight, a.Good, a.JudgedAt)).ToList()))
                    .Select((r, index) => (r.ParticipationId, Place: index + 1)))
                .ToDictionary(r => r.ParticipationId, r => r.Place);

        bool managesMeet = MeetOperatorAccess.ForMeet(httpContextService, meet.Days, timeProvider).IsSuccess;
        BodyWeightPrivacy bodyWeightPrivacy = await BodyWeightPrivacy.LoadAsync(dbContext, meet, timeProvider, cancellationToken);

        DateOnly meetDate = DateOnly.FromDateTime(meet.StartDate);

        List<MeetParticipation> participations = rows
            .Select(r =>
            {
                string ageCategoryLabel = r.HasAgeCategory && r.AgeCategorySlug != null
                    ? r.AgeCategorySlug.ToAgeCategoryLabel(r.Gender)
                    : string.Empty;
                string ageCategorySlug = r.HasAgeCategory ? r.AgeCategorySlug ?? string.Empty : string.Empty;

                decimal ipfPoints = IpfPoints.ForParticipation(
                    r.Disqualified,
                    r.Category,
                    r.IsRaw,
                    r.Gender,
                    r.Weight,
                    r.Total,
                    r.Benchpress).Value;

                List<MeetAttempt> attempts = r.Attempts
                    .Select(a => MeetAttemptRecords.ToMeetAttempt(a.Discipline, a.Round, a.Weight, a.Good, a.Records, r.Gender))
                    .ToList();

                decimal displayTotal = ParticipationDisplayTotal.Compute(r.Category, r.Total, attempts);

                return new MeetParticipation(
                    r.ParticipationId,
                    r.MeetId,
                    r.Place,
                    r.Athlete,
                    r.AthleteSlug,
                    r.GenderDisplay,
                    r.YearOfBirth,
                    ageCategoryLabel,
                    ageCategorySlug,
                    r.WeightCategory,
                    r.Club,
                    r.ClubSlug,
                    r.ClubLogoImageFilename,
                    r.Country.ToParticipationCountry(),
                    managesMeet || bodyWeightPrivacy.IsPublic(r.LiftingGroupId, r.HasAttempt) ? r.Weight : null,
                    displayTotal,
                    ipfPoints,
                    r.Disqualified,
                    attempts)
                {
                    WeightCategoryMaxWeight = r.WeightCategoryMaxWeight,
                    TotalRecordAgeCategories = MeetAttemptRecords.TotalRecordAgeCategories(r.Attempts.Select(a => a.Records), r.Gender),
                    PointsRank = pointsRanks.TryGetValue(r.ParticipationId, out int pointsRank) ? pointsRank : null,
                    AgeCategoryPlace = ageCategoryPlaces.TryGetValue(r.ParticipationId, out int ageCategoryPlace) ? ageCategoryPlace : null,
                    HasRecord = r.HasRecord,
                    ClubId = r.ClubId,
                    BannedOnMeetDate = isAdmin && r.BannedOnMeetDate,
                    RegisteredWeightCategory = r.RegisteredWeightCategory,
                    EligibleAgeCategorySlugs = AgeCategory.ResolveAllowedSlugs(r.AthleteDoB, meetDate, meet.AgeGroups),
                };
            })
            .ToList();

        return participations
            .OrderBy(p => p.Rank <= 0)
            .ThenBy(p => p.Rank)
            .ThenBy(p => p.Athlete, StringComparer.Ordinal)
            .ToList();
    }
}
