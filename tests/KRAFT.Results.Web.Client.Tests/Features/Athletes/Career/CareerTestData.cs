using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Career;

internal static class CareerTestData
{
    internal static AthleteParticipation Participation(
        string meet = "Íslandsmót 2024",
        string? meetSlug = null,
        string meetType = Constants.Powerlifting,
        DateOnly? date = null,
        int rank = 1,
        bool isDisqualified = false,
        bool isClassic = true,
        decimal squat = 245.0m,
        decimal bench = 147.5m,
        decimal deadlift = 310.0m,
        decimal total = 702.5m,
        decimal? ipfPoints = 90.01m,
        string weightCategory = "-83",
        string ageCategory = "Opinn flokkur",
        decimal? bodyWeight = 82.50m,
        IReadOnlyList<Discipline>? recordDisciplines = null) =>
        new(
            Date: date ?? new DateOnly(2024, 3, 15),
            Meet: meet,
            MeetSlug: meetSlug ?? $"mot-{Guid.NewGuid():N}",
            MeetType: meetType,
            Club: null,
            ClubSlug: null,
            Rank: rank,
            WeightCategory: weightCategory,
            AgeCategory: ageCategory,
            BodyWeight: bodyWeight,
            Squat: squat,
            Benchpress: bench,
            Deadlift: deadlift,
            Total: total,
            Wilks: 0,
            IpfPoints: ipfPoints,
            IsDisqualified: isDisqualified,
            IsClassic: isClassic,
            CurrentRecordDisciplines: recordDisciplines ?? []);
}
