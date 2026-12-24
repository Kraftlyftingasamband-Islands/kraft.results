using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

internal static class MeetCounts
{
    // DOMAIN.md § Registration vs competitor count: registered lifters are counted while they are listed, also after
    // the meet has started, and an upcoming meet's count reads as registrations.
    internal static bool CountsRegistrations(MeetSummary meet) => meet.ShowsRegistrations || meet.IsUpcoming;
}
