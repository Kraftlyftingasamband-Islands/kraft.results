using System.Linq.Expressions;

using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Athletes;

// Active: competed in the current or previous calendar year, and Icelandic by nationality
// or by current club (DOMAIN.md § Active athlete).
internal static class ActiveAthleteRule
{
    internal static int ActiveFromYear(DateTime today) => today.Year - 1;

    internal static DateTime ActiveFrom(DateTime today) =>
        new(ActiveFromYear(today), 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    internal static Expression<Func<AthleteWithCurrentClub, bool>> On(DateTime today)
    {
        DateTime activeFrom = ActiveFrom(today);
        Expression<Func<Participation, bool>> competed = Competed.On(today);

        return x => (x.Athlete.Country == Country.Iceland || (x.Club != null && x.Club.Country == Country.Iceland))
            && x.Athlete.Participations.AsQueryable().Where(competed).Any(p => p.Meet.StartDate >= activeFrom);
    }
}
