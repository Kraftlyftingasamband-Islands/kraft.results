using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed record class ResultInputs(bool BannedOnMeetDate, IReadOnlyList<Discipline> RequiredDisciplines);
