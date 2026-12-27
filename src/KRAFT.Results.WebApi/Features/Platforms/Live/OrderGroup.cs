using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed record class OrderGroup(int GroupId, DayPart DayPart, int Number);
