using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Athletes.SetKennitala;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.CreateForClub;

// A club adds its own new lifter (DOMAIN.md § Club history). A lifter already known by kennitala, name or date of
// birth is never created twice; a club switch stays with KRAFT.
internal sealed class CreateClubAthleteHandler(
    ILogger<CreateClubAthleteHandler> logger,
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    public async Task<Result<CreateAthleteResponse>> Handle(string clubSlug, CreateClubAthleteCommand command, CancellationToken cancellationToken)
    {
        Club? club = await dbContext.Set<Club>().FirstOrDefaultAsync(c => c.Slug == clubSlug, cancellationToken);

        if (club is null)
        {
            return ClubErrors.ClubNotFound;
        }

        Result<ClubAdminAccess> accessResult = await ClubAdminAccess.ForClubAsync(dbContext, httpContextService, club.ClubId, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        ClubAdminAccess access = accessResult.FromResult();

        Result<Kennitala> kennitalaResult = Kennitala.Create(command.Kennitala ?? string.Empty);

        if (kennitalaResult.IsFailure)
        {
            return kennitalaResult.Error;
        }

        Kennitala kennitala = kennitalaResult.FromResult();

        if (command.ClubStartDate is not DateOnly clubStartDate)
        {
            return ClubHistoryErrors.StartDateRequired;
        }

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // Global admins may record a future date, as on the admin endpoints (DOMAIN.md § Club history).
        if (!access.IsGlobalAdmin && clubStartDate > today)
        {
            return ClubHistoryErrors.StartDateInFuture;
        }

        Result<Country> countryResult = Country.FromCode(command.CountryCode ?? string.Empty);

        if (countryResult.IsFailure)
        {
            return countryResult.Error;
        }

        string firstName = command.FirstName ?? string.Empty;
        string lastName = command.LastName ?? string.Empty;

        Result<Athlete> saved = await KennitalaWriteLock.RunAsync<Result<Athlete>>(
            dbContext,
            async () =>
            {
                Result known = await CheckNotKnownAsync(club.ClubId, kennitala, firstName, lastName, today, cancellationToken);

                if (known.IsFailure)
                {
                    return known.Error;
                }

                IReadOnlySet<string> takenSlugs = await GetTakenSlugsAsync(firstName, lastName, cancellationToken);

                Result<Athlete> athleteResult = Athlete.CreateForClub(
                    access.Caller,
                    kennitala,
                    firstName,
                    lastName,
                    command.Gender ?? string.Empty,
                    countryResult.FromResult(),
                    club,
                    clubStartDate,
                    enteredByClub: !access.IsGlobalAdmin,
                    takenSlugs);

                if (athleteResult.IsFailure)
                {
                    return athleteResult;
                }

                Athlete athlete = athleteResult.FromResult();
                dbContext.Set<Athlete>().Add(athlete);
                await dbContext.SaveChangesAsync(cancellationToken);

                return athlete;
            },
            error => error,
            cancellationToken);

        if (saved.IsFailure)
        {
            logger.LogWarning("Club {ClubSlug} could not add a new athlete: {Code}", clubSlug, saved.Error.Code);
            return saved.Error;
        }

        Athlete created = saved.FromResult();

        logger.LogInformation("Club {ClubSlug} added athlete {AthleteId}", clubSlug, created.AthleteId);

        return new CreateAthleteResponse(created.AthleteId, created.Slug);
    }

    // The kennitala decides first: in the club already, or elsewhere and needing a switch. Then the name and date of
    // birth check that KRAFT's own creation runs.
    private async Task<Result> CheckNotKnownAsync(int clubId, Kennitala kennitala, string firstName, string lastName, DateOnly today, CancellationToken cancellationToken)
    {
        KennitalaHolder? holder = await dbContext.Set<Athlete>()
            .Where(a => a.Kennitala == kennitala)
            .WithCurrentClub(today)
            .Select(a => new KennitalaHolder(a.Club == null ? null : a.Club.ClubId))
            .FirstOrDefaultAsync(cancellationToken);

        if (holder is not null)
        {
            return holder.ClubId == clubId ? AthleteErrors.KennitalaInClub : AthleteErrors.KennitalaInOtherClub;
        }

        bool sameNameAndBirth = await SameNameAndBirth.AnyAsync(dbContext.Set<Athlete>(), firstName, lastName, kennitala.DateOfBirth, cancellationToken);

        return sameNameAndBirth ? AthleteErrors.AlreadyRegistered : Result.Success();
    }

    private async Task<IReadOnlySet<string>> GetTakenSlugsAsync(string firstName, string lastName, CancellationToken cancellationToken)
    {
        string prefix = Athlete.BaseSlug(firstName, lastName).SuffixedPrefix(Athlete.SlugMaxLength);

        List<string> slugs = await dbContext.Set<Athlete>()
            .Where(a => a.Slug.StartsWith(prefix))
            .Select(a => a.Slug)
            .ToListAsync(cancellationToken);

        // The unique index compares slugs under the database's case-insensitive collation.
        return slugs.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record class KennitalaHolder(int? ClubId);
}
