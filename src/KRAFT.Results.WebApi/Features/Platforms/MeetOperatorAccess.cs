using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Services;

namespace KRAFT.Results.WebApi.Features.Platforms;

// Who may prepare and run a meet (DOMAIN.md § User). Roles come from the login token, so a removed meet operator
// keeps access until the token expires. An admin always passes; a meet operator only up to the meet's last day.
internal sealed record class MeetOperatorAccess(bool IsAdmin)
{
    internal const string AdminRole = "Admin";
    internal const string MeetOperatorRole = "MeetOperator";

    internal static Result<MeetOperatorAccess> ForMeet(IHttpContextService httpContextService, MeetDays days, TimeProvider timeProvider)
    {
        if (httpContextService.IsInRole(AdminRole))
        {
            return new MeetOperatorAccess(IsAdmin: true);
        }

        if (!httpContextService.IsInRole(MeetOperatorRole))
        {
            return MeetOperatorErrors.Forbidden;
        }

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        if (today > days.LastDay)
        {
            return MeetOperatorErrors.MeetEnded;
        }

        return new MeetOperatorAccess(IsAdmin: false);
    }
}
