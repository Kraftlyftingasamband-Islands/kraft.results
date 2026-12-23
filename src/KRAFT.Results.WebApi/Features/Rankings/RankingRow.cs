using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Rankings;

internal sealed record class RankingRow(
    int AthleteId,
    string AthleteName,
    string AthleteSlug,
    string? ProfileImageFilename,
    string? Club,
    DateOnly? DateOfBirth,
    string Gender,
    decimal Squat,
    decimal Benchpress,
    decimal Deadlift,
    decimal Total,
    decimal BodyWeight,
    bool ShowBodyWeight,
    bool IsRaw,
    string MeetSlug,
    string MeetTitle,
    DateTime MeetDate)
{
    internal decimal Result(RankingDiscipline discipline) => discipline switch
    {
        RankingDiscipline.Squat => Squat,
        RankingDiscipline.Bench => Benchpress,
        RankingDiscipline.Deadlift => Deadlift,
        _ => Total,
    };

    // DOMAIN.md § Rankings: squat and deadlift are scored with the powerlifting formula on the lift alone.
    internal decimal Points(RankingDiscipline discipline)
    {
        MeetCategory category = discipline == RankingDiscipline.Bench
            ? MeetCategory.Benchpress
            : MeetCategory.Powerlifting;

        return IpfPoints.Create(IsRaw, ValueObjects.Gender.Parse(Gender), category, BodyWeight, Result(discipline)).Value;
    }

    internal RankingEntry ToEntry(int rank, RankingDiscipline discipline, decimal points) => new(
        rank,
        AthleteName,
        AthleteSlug,
        ProfileImageFilename,
        Club,
        DateOfBirth?.Year,
        Result(discipline),
        ShowBodyWeight ? BodyWeight : null,
        points,
        IsRaw,
        MeetSlug,
        MeetTitle,
        DateOnly.FromDateTime(MeetDate));
}
