namespace KRAFT.Results.Contracts.Claims;

/// <summary>
/// What the athlete page offers the caller. <see cref="ClaimId"/> and <see cref="RequestedOn"/> are set
/// only for <see cref="AthleteClaimOffer.Waiting"/>, the caller's own waiting claim.
/// </summary>
public sealed record class AthleteClaimState(AthleteClaimOffer Offer, int? ClaimId, DateTime? RequestedOn)
{
    public static AthleteClaimState CanClaim { get; } = new(AthleteClaimOffer.CanClaim, null, null);

    public static AthleteClaimState Mine { get; } = new(AthleteClaimOffer.Mine, null, null);

    public static AthleteClaimState NotOffered { get; } = new(AthleteClaimOffer.NotOffered, null, null);

    public static AthleteClaimState Waiting(int claimId, DateTime requestedOn) =>
        new(AthleteClaimOffer.Waiting, claimId, requestedOn);
}
