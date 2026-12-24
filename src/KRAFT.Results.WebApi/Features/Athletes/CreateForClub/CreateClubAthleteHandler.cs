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

        if (command.ClubStartDate is not DateOnly clubStartDate)
        {
            return ClubHistoryErrors.StartDateRequired;
        }

        Result<Kennitala> kennitalaResult = Kennitala.Create(command.Kennitala ?? string.Empty);

        if (kennitalaResult.IsFailure)
        {
            return kennitalaResult.Error;
        }

        Kennitala kennitala = kennitalaResult.FromResult();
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

        Result<Athlete> athleteResult = Athlete.CreateForClub(
            access.Caller,
            kennitala,
            command.FirstName ?? string.Empty,
            command.LastName ?? string.Empty,
            command.Gender ?? string.Empty,
            countryResult.FromResult(),
            club,
            clubStartDate,
            enteredByClub: !access.IsGlobalAdmin);

        if (athleteResult.IsFailure)
        {
            return athleteResult.Error;
        }

        Athlete athlete = athleteResult.FromResult();

        Result saved = await KennitalaWriteLock.RunAsync(
            dbContext,
            async () =>
            {
                Result known = await CheckNotKnownAsync(club.ClubId, kennitala, athlete, today, cancellationToken);

                if (known.IsFailure)
                {
                    return known;
                }

                dbContext.Set<Athlete>().Add(athlete);
                await dbContext.SaveChangesAsync(cancellationToken);

                return Result.Success();
            },
            cancellationToken);

        if (saved.IsFailure)
        {
            logger.LogWarning("Club {ClubSlug} could not add a new athlete: {Code}", clubSlug, saved.Error.Code);
            return saved.Error;
        }

        logger.LogInformation("Club {ClubSlug} added athlete {AthleteId}", clubSlug, athlete.AthleteId);

        return new CreateAthleteResponse(athlete.AthleteId, athlete.Slug);
    }

    // The kennitala decides first: in the club already, or elsewhere and needing a switch. Then the name and date of
    // birth check that KRAFT's own creation runs.
    private async Task<Result> CheckNotKnownAsync(int clubId, Kennitala kennitala, Athlete athlete, DateOnly today, CancellationToken cancellationToken)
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

        bool sameNameAndBirth = await dbContext.Set<Athlete>()
            .Where(a => a.Firstname == athlete.Firstname && a.Lastname == athlete.Lastname)
            .AnyAsync(a => a.DateOfBirth == null || a.DateOfBirth == athlete.DateOfBirth, cancellationToken);

        return sameNameAndBirth ? AthleteErrors.AlreadyRegistered : Result.Success();
    }

    private sealed record class KennitalaHolder(int? ClubId);
}
