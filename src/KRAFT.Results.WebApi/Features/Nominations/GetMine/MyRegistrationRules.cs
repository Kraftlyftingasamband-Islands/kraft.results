using System.Linq.Expressions;

using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.WebApi.Features.Nominations.GetMine;

// Which of the lifter's registrations and requests "Mínar skráningar" shows, and as what (DOMAIN.md § Registration).
internal static class MyRegistrationRules
{
    // A request the lifter withdrew shows as if never made.
    internal static readonly Expression<Func<Nomination, bool>> IsShown =
        n => !(n.RequestedOn != null && n.ApprovedOn == null && n.DeclinedOn == null && n.WithdrawnOn != null);

    // One row per meet: the registration, otherwise the unanswered request, otherwise the latest declined request,
    // otherwise the latest withdrawn registration. Lower comes first.
    internal static int Priority(DateTime? withdrawnOn, bool isRequest, bool isDeclined) => (withdrawnOn, isRequest, isDeclined) switch
    {
        (null, false, _) => 0,
        (null, true, _) => 1,
        (_, _, true) => 2,
        _ => 3,
    };

    // isRequest holds for a request not approved.
    internal static MyRegistrationStatus Status(
        DateTime? withdrawnOn,
        bool isRequest,
        bool isDeclined,
        string? removalReason,
        NominationMeet meet,
        DateOnly today) => (withdrawnOn, isRequest, isDeclined, removalReason) switch
        {
            (null, true, _, _) => meet.IsAfterDeadlineOn(today) ? MyRegistrationStatus.Lapsed : MyRegistrationStatus.Waiting,
            (null, _, _, _) => MyRegistrationStatus.Registered,
            (_, _, true, _) => MyRegistrationStatus.Declined,
            (_, _, _, not null) => MyRegistrationStatus.RemovedByKraft,
            _ => MyRegistrationStatus.WithdrawnByClub,
        };
}
