using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;

// IsOpen is whether the meet takes registrations today, as "Næstu mót" on "Mitt félag" counts them.
internal sealed record class WaitingNominationRequestRow(int? ClubId, bool IsOpen, WaitingNominationRequest Request);
