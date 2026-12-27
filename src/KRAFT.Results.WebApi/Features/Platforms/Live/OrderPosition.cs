using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed record class OrderPosition(OrderGroup Group, Discipline Discipline, short Round);
