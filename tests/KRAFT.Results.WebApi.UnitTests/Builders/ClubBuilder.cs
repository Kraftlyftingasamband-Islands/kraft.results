using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Helpers;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.UnitTests.Builders;

internal sealed class ClubBuilder
{
    private readonly string _title = "Test team";
    private readonly string _titleShort = "TTM";
    private readonly Country _country = Country.Iceland;
    private int _clubId;

    public ClubBuilder WithId(int clubId)
    {
        _clubId = clubId;
        return this;
    }

    public Club Build()
    {
        Club club = Club.Create(new UserBuilder().Build(), _title, _titleShort, _title, _country).FromResult();
        ParticipationTestHelper.SetProperty(club, nameof(Club.ClubId), _clubId);
        return club;
    }
}
