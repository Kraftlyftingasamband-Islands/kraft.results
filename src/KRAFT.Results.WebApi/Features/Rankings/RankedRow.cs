using KRAFT.Results.Contracts.Rankings;

namespace KRAFT.Results.WebApi.Features.Rankings;

internal sealed record class RankedRow(int Rank, RankingRow Row, decimal Points)
{
    internal RankingEntry ToEntry(RankingDiscipline discipline) => Row.ToEntry(Rank, discipline, Points);
}
