using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.Features.Athletes.GetPersonalBests;

internal sealed record class ResultGroup(Discipline Discipline, bool IsRaw, MeetCategory Category);
