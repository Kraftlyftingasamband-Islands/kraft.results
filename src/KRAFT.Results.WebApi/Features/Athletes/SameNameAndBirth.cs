using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes;

// An athlete without a date of birth could be the same person, so it counts as a match.
internal static class SameNameAndBirth
{
    internal static Task<bool> AnyAsync(IQueryable<Athlete> athletes, string firstName, string lastName, DateOnly dateOfBirth, CancellationToken cancellationToken) =>
        athletes
        .Where(x => x.Firstname == firstName)
        .Where(x => x.Lastname == lastName)
        .Where(x => x.DateOfBirth == null || x.DateOfBirth == dateOfBirth)
        .AnyAsync(cancellationToken);
}
