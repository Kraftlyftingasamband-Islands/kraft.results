using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.TeamCompetition.FinalTeamCompetitionSeason;

public sealed class IsFinalTests
{
    private const int CurrentYear = 2026;

    [Fact]
    public void IsFinal_WhenYearHasEnded()
    {
        WebApi.Features.TeamCompetition.FinalTeamCompetitionSeason.IsFinal(CurrentYear - 1, CurrentYear, [false]).ShouldBeTrue();
    }

    [Fact]
    public void IsFinal_WhenEveryLatestMeetHasPublishedResults()
    {
        WebApi.Features.TeamCompetition.FinalTeamCompetitionSeason.IsFinal(CurrentYear, CurrentYear, [true, true]).ShouldBeTrue();
    }

    [Fact]
    public void IsNotFinal_WhenOneLatestMeetLacksPublishedResults()
    {
        WebApi.Features.TeamCompetition.FinalTeamCompetitionSeason.IsFinal(CurrentYear, CurrentYear, [true, false]).ShouldBeFalse();
    }

    [Fact]
    public void IsNotFinal_WhenCurrentYearHasNoTeamCompetitionMeet()
    {
        WebApi.Features.TeamCompetition.FinalTeamCompetitionSeason.IsFinal(CurrentYear, CurrentYear, []).ShouldBeFalse();
    }

    [Fact]
    public void IsNotFinal_WhenYearIsInTheFuture()
    {
        WebApi.Features.TeamCompetition.FinalTeamCompetitionSeason.IsFinal(CurrentYear + 1, CurrentYear, [true]).ShouldBeFalse();
    }
}
