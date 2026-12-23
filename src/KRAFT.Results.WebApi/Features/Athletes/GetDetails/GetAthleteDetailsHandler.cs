using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.GetDetails;

internal sealed class GetAthleteDetailsHandler(ResultsDbContext dbContext)
{
    public async Task<AthleteDetails?> Handle(string slug, CancellationToken cancellationToken)
    {
        var row = await dbContext.Set<Athlete>()
            .Where(x => x.Slug == slug)
            .WithCurrentClub(CurrentClub.Today())
            .Select(x => new
            {
                x.Athlete.Slug,
                Name = $"{x.Athlete.Firstname} {x.Athlete.Lastname}",
                x.Athlete.DateOfBirth,
                x.Athlete.Gender,
                Club = x.Club != null ? x.Club.TitleFull : null,
                ClubSlug = x.Club != null ? x.Club.Slug : null,
                ClubShortTitle = x.Club != null ? x.Club.TitleShort : null,
                ClubLogoImageFilename = x.Club != null ? x.Club.LogoImageFilename : null,
                x.Athlete.ProfileImageFilename,
                LatestWeightCategory = x.Athlete.Participations
                    .Where(p => !p.Disqualified)
                    .Where(p => p.Meet.PublishedResults)
                    .OrderByDescending(p => p.Meet.StartDate)
                    .ThenByDescending(p => p.ParticipationId)
                    .Select(p => p.WeightCategory.Title)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        return new AthleteDetails(
            row.Slug,
            row.Name,
            row.DateOfBirth != null && row.DateOfBirth.Value.Year > 0 ? row.DateOfBirth.Value.Year : null,
            row.Club,
            row.ClubSlug,
            row.ClubShortTitle,
            row.ClubLogoImageFilename,
            row.ProfileImageFilename,
            ResolveAgeCategory(row.DateOfBirth, row.Gender),
            row.LatestWeightCategory);
    }

    private static string? ResolveAgeCategory(DateOnly? dateOfBirth, string gender)
    {
        // A missing date of birth would resolve to "open"; the client hides the tag instead of showing a guess.
        if (dateOfBirth is null)
        {
            return null;
        }

        string slug = AgeCategory.ResolveSlug(dateOfBirth, DateOnly.FromDateTime(DateTime.UtcNow));
        return DisplayNames.ResolveAgeCategoryLabel(slug, slug, gender);
    }
}
