using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.Create;

internal sealed class CreateAthleteHandler
{
    private readonly ILogger<CreateAthleteHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;

    public CreateAthleteHandler(ILogger<CreateAthleteHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result<CreateAthleteResponse>> Handle(CreateAthleteCommand command, CancellationToken cancellationToken)
    {
        Result<User> creatorResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (creatorResult.IsFailure)
        {
            return creatorResult.Error;
        }

        User creator = creatorResult.FromResult();

        if (await IsDuplicateAthlete(command.FirstName, command.LastName, command.DateOfBirth, cancellationToken))
        {
            _logger.LogWarning(
                "Failed to create athlete {First} {Last}: Athlete with date of birth {DateOfBirth:yyyy-MM-dd} already exists",
                command.FirstName,
                command.LastName,
                command.DateOfBirth);
            return AthleteErrors.AlreadyExists;
        }

        Result<Country> countryResult = Country.FromCode(command.CountryCode);

        if (countryResult.IsFailure)
        {
            _logger.LogWarning(
                "Failed to create athlete {First} {Last}: Country code '{CountryCode}' is invalid",
                command.FirstName,
                command.LastName,
                command.CountryCode);

            return countryResult.Error;
        }

        Country country = countryResult.FromResult();

        if (command.ClubId is not int clubId)
        {
            _logger.LogWarning(
                "Failed to create athlete {First} {Last}: No club was given",
                command.FirstName,
                command.LastName);

            return AthleteErrors.ClubRequired;
        }

        Club? club = await GetClubAsync(clubId, cancellationToken);

        if (club is null)
        {
            _logger.LogWarning(
                "Failed to create athlete {First} {Last}: Club with Id {ClubId} does not exist",
                command.FirstName,
                command.LastName,
                clubId);

            return ClubErrors.ClubDoesNotExist(clubId);
        }

        Result<Athlete> result = Athlete.Create(
            creator: creator,
            firstName: command.FirstName,
            lastName: command.LastName,
            gender: command.Gender,
            country: country,
            dateOfBirth: command.DateOfBirth,
            club: club,
            clubStartDate: command.ClubStartDate ?? new DateOnly(DateTime.UtcNow.Year, 1, 1));

        if (result.IsFailure)
        {
            return result.Error;
        }

        Athlete athlete = result.FromResult();
        _dbContext.Set<Athlete>().Add(athlete);

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created athlete {First} {Last} with Id {AthleteId}", athlete.Firstname, athlete.Lastname, athlete.AthleteId);

        return new CreateAthleteResponse(athlete.AthleteId, athlete.Slug);
    }

    private Task<Club?> GetClubAsync(int clubId, CancellationToken cancellationToken) =>
        _dbContext.Set<Club>()
        .Where(x => x.ClubId == clubId)
        .FirstOrDefaultAsync(cancellationToken);

    private Task<bool> IsDuplicateAthlete(string firstName, string lastName, DateOnly dateOfBirth, CancellationToken cancellationToken) =>
        _dbContext.Set<Athlete>()
        .Where(x => x.Firstname == firstName)
        .Where(x => x.Lastname == lastName)
        .Where(x => x.DateOfBirth == null || x.DateOfBirth == dateOfBirth)
        .AnyAsync(cancellationToken);
}
