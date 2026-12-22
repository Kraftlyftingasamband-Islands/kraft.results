namespace KRAFT.Results.WebApi.Features.Rankings;

internal static class RankingDisciplineParser
{
    // An unknown value ranks the total rather than answering 400, so an old or hand-edited address still loads.
    internal static RankingDiscipline Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "squat" => RankingDiscipline.Squat,
        "bench" => RankingDiscipline.Bench,
        "deadlift" => RankingDiscipline.Deadlift,
        _ => RankingDiscipline.Total,
    };
}
