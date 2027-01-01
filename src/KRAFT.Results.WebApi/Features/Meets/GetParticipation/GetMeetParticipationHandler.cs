using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetParticipation;

internal sealed class GetMeetParticipationHandler(ResultsDbContext dbContext)
{
    public async Task<MeetParticipation?> Handle(int meetId, int participationId, CancellationToken cancellationToken)
    {
        var row = await dbContext.Set<Meet>()
            .Where(meet => EF.Property<int>(meet, "MeetId") == meetId)
            .SelectMany(meet => meet.Participations
                .Where(p => p.ParticipationId == participationId)
                .Select(p => new
                {
                    p.ParticipationId,
                    p.MeetId,
                    p.Place,
                    p.AgeCategoryId,
                    p.WeightCategoryId,
                    Athlete = p.Athlete.Firstname + " " + p.Athlete.Lastname,
                    AthleteSlug = p.Athlete.Slug,
                    p.Athlete.Gender,
                    AthleteDoB = p.Athlete.DateOfBirth,
                    MeetStartDate = meet.StartDate,
                    MeetAgeGroups = meet.AgeGroups,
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
                    IsRaw = meet.IsRaw,
                    meet.Category,
                    p.Disqualified,
                    BannedOnMeetDate = p.Athlete.Bans.Any(b => b.FromDate.Date <= meet.StartDate.Date && b.ToDate.Date >= meet.StartDate.Date),
                    GenderDisplay = p.Athlete.Gender == "f" ? "Konur" : "Karlar",
                    RegisteredWeightCategory = dbContext.Set<Nomination>()
                        .Where(NominationQueries.IsRegistration)
                        .Where(n => n.ParticipationId == p.ParticipationId)
                        .Join(dbContext.Set<WeightCategory>(), n => n.WeightCategoryId, w => w.WeightCategoryId, (n, w) => w.Title)
                        .FirstOrDefault(),
                    Attempts = p.Attempts
                        .Where(a => a.Round < 4)
                        .Select(a => new
                        {
                            a.Discipline,
                            a.Round,
                            a.Weight,
                            a.Good,
                            Records = a.Records.AsQueryable()
                                .Where(MeetRecordFilter.SetAtMeet)
                                .Select(MeetAttemptRecords.ToRow)
                                .ToList(),
                        }),
                }))
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        string ageCategoryLabel = row.HasAgeCategory && row.AgeCategorySlug != null
            ? row.AgeCategorySlug.ToAgeCategoryLabel(row.Gender)
            : string.Empty;
        string ageCategorySlug = row.HasAgeCategory ? row.AgeCategorySlug ?? string.Empty : string.Empty;

        decimal ipfPoints = IpfPoints.ForParticipation(
            row.Disqualified,
            row.Category,
            row.IsRaw,
            row.Gender,
            row.Weight,
            row.Total,
            row.Benchpress).Value;

        List<MeetAttempt> attempts = row.Attempts
            .Select(a => MeetAttemptRecords.ToMeetAttempt(a.Discipline, a.Round, a.Weight, a.Good, a.Records, row.Gender))
            .ToList();

        IReadOnlyList<Discipline> disciplines = row.Category.GetDisciplines();
        decimal displayTotal = row.Disqualified ? 0m : ComputeDisplayTotal(disciplines, attempts);

        return new MeetParticipation(
            row.ParticipationId,
            row.MeetId,
            row.Place,
            row.Athlete,
            row.AthleteSlug,
            row.GenderDisplay,
            row.YearOfBirth,
            ageCategoryLabel,
            ageCategorySlug,
            row.WeightCategory,
            row.Club,
            row.ClubSlug,
            row.ClubLogoImageFilename,
            row.Country.ToParticipationCountry(),
            row.Weight,
            displayTotal,
            ipfPoints,
            row.Disqualified,
            attempts)
        {
            WeightCategoryMaxWeight = row.WeightCategoryMaxWeight,
            TotalRecordAgeCategories = MeetAttemptRecords.TotalRecordAgeCategories(row.Attempts.Select(a => a.Records), row.Gender),
            ClubId = row.ClubId,
            BannedOnMeetDate = row.BannedOnMeetDate,
            RegisteredWeightCategory = row.RegisteredWeightCategory,
            EligibleAgeCategorySlugs = AgeCategory.ResolveAllowedSlugs(row.AthleteDoB, DateOnly.FromDateTime(row.MeetStartDate), row.MeetAgeGroups),
        };
    }

    private static decimal ComputeDisplayTotal(IReadOnlyList<Discipline> disciplines, IEnumerable<MeetAttempt> attempts)
    {
        decimal total = 0m;

        foreach (Discipline disc in disciplines)
        {
            decimal best = attempts
                .Where(a => a.Discipline == disc && a.IsGood)
                .Select(a => a.Weight)
                .DefaultIfEmpty(0m)
                .Max();

            if (disciplines.Count > 1 && best == 0)
            {
                return 0m;
            }

            total += best;
        }

        return total;
    }
}
