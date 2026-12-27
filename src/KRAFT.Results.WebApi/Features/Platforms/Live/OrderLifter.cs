namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// A lot number of 0 means none.
internal sealed record class OrderLifter(int ParticipationId, int GroupId, int LotNo, string Name);
