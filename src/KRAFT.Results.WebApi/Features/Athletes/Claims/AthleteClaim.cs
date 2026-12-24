using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

// A user's claim that an athlete is them (DOMAIN.md § Athlete claims). A claim is never deleted when it
// ends; it keeps who asked, answered, withdrew or undid it, with usernames as text so they survive a
// deleted account.
internal sealed class AthleteClaim
{
    internal const int UsernameMaxLength = 50;
    internal const int StatusMaxLength = 20;

    // For EF Core
    private AthleteClaim()
    {
    }

    public int AthleteClaimId { get; private set; }

    public int? UserId { get; private set; }

    public string Username { get; private set; } = null!;

    public int AthleteId { get; private set; }

    public AthleteClaimStatus Status { get; private set; }

    public DateTime RequestedOn { get; private set; }

    public string RequestedBy { get; private set; } = null!;

    public DateTime? AnsweredOn { get; private set; }

    public string? AnsweredBy { get; private set; }

    public DateTime? WithdrawnOn { get; private set; }

    public string? WithdrawnBy { get; private set; }

    public DateTime? UndoneOn { get; private set; }

    public string? UndoneBy { get; private set; }

    internal static AthleteClaim Request(User user, Athlete athlete) =>
        new()
        {
            UserId = user.UserId,
            Username = user.Username,
            AthleteId = athlete.AthleteId,
            Status = AthleteClaimStatus.Waiting,
            RequestedOn = DateTime.UtcNow,
            RequestedBy = user.Username,
        };

    internal Result Approve(User approver) => Answer(approver, AthleteClaimStatus.Approved);

    internal Result Reject(User rejecter) => Answer(rejecter, AthleteClaimStatus.Rejected);

    internal Result Withdraw(User withdrawer)
    {
        if (Status != AthleteClaimStatus.Waiting)
        {
            return AthleteClaimErrors.NotWaiting;
        }

        Status = AthleteClaimStatus.Withdrawn;
        WithdrawnOn = DateTime.UtcNow;
        WithdrawnBy = withdrawer.Username;

        return Result.Success();
    }

    internal Result Undo(User undoer)
    {
        if (Status != AthleteClaimStatus.Approved)
        {
            return AthleteClaimErrors.NotApproved;
        }

        Status = AthleteClaimStatus.Undone;
        UndoneOn = DateTime.UtcNow;
        UndoneBy = undoer.Username;

        return Result.Success();
    }

    private Result Answer(User answerer, AthleteClaimStatus outcome)
    {
        if (Status != AthleteClaimStatus.Waiting)
        {
            return AthleteClaimErrors.NotWaiting;
        }

        Status = outcome;
        AnsweredOn = DateTime.UtcNow;
        AnsweredBy = answerer.Username;

        return Result.Success();
    }
}
