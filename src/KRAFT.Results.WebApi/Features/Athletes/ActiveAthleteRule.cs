using System.Linq.Expressions;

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

    internal static Expression<Func<Athlete, bool>> On(DateTime today)
    {
        DateTime activeFrom = ActiveFrom(today);
        Expression<Func<Participation, bool>> competed = Competed.On(today);

        return x => (x.Country == Country.Iceland || (x.Club != null && x.Club.Country == Country.Iceland))
            && x.Participations.AsQueryable().Where(competed).Any(p => p.Meet.StartDate >= activeFrom);
    }
}
