using KRAFT.Results.WebApi.Features.Clubs;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal sealed class AthleteWithCurrentClub
{
    public required Athlete Athlete { get; init; }

    public Club? Club { get; init; }
}
