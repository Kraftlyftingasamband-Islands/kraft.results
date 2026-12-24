namespace KRAFT.Results.WebApi.Features.Nominations;

internal sealed record class AnsweredRequest(NominationMeet Meet, Nomination Nomination, DateTime Now);
