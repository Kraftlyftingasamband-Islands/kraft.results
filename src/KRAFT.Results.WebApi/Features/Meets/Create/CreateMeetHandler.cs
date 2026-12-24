using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.Create;

internal sealed class CreateMeetHandler
{
    private const string SlugIndexName = "IX_Meets_Slug_Unique";

    private readonly ILogger<CreateMeetHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;

    public CreateMeetHandler(ILogger<CreateMeetHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result<string>> Handle(CreateMeetCommand command, CancellationToken cancellationToken)
    {
        Result<User> creatorResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (creatorResult.IsFailure)
        {
            return creatorResult.Error;
        }

        User creator = creatorResult.FromResult();

        if (await IsDuplicateAsync(command.Title, command.StartDate, cancellationToken))
        {
            _logger.LogWarning("A meet with the title '{Title}' and start date '{StartDate}' already exists.", command.Title, command.StartDate);
            return MeetErrors.MeetExists(command.Title, command.StartDate);
        }

        MeetCategory category = (MeetCategory)(command.MeetTypeId ?? 1);

        if (!Enum.IsDefined(category))
        {
            _logger.LogWarning("Meet category {Id} is not a valid MeetCategory value", command.MeetTypeId);
            return MeetErrors.MeetTypeNotFound;
        }

        IReadOnlySet<string> takenSlugs = await GetTakenSlugsAsync(command.Title, command.StartDate, cancellationToken);

        Result<Meet> result = Meet.Create(
            creator,
            category,
            command.Title,
            command.StartDate,
            takenSlugs,
            command.EndDate,
            command.CalcPlaces,
            command.Text,
            command.Location,
            command.PublishedResults,
            command.ResultModeId,
            command.PublishedInCalendar,
            command.IsInTeamCompetition,
            command.ShowTeamPoints,
            command.RecordsPossible,
            command.IsRaw,
            command.IsInternational,
            command.RegistrationOpensOn,
            command.IsChampionship,
            command.AgeGroups);

        if (result.IsFailure)
        {
            return result.Error;
        }

        Meet meet = result.FromResult();

        _dbContext.Set<Meet>().Add(meet);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sqlEx
            && sqlEx.Message.Contains(SlugIndexName, StringComparison.Ordinal))
        {
            _logger.LogWarning(ex, "Another meet took the slug '{Slug}' while this one was being created.", meet.Slug);
            return MeetErrors.SlugExists;
        }

        return meet.Slug;
    }

    private async Task<IReadOnlySet<string>> GetTakenSlugsAsync(string title, DateOnly startDate, CancellationToken cancellationToken)
    {
        string prefix = Meet.BaseSlug(title, startDate).SuffixedPrefix(Meet.SlugMaxLength);

        List<string> slugs = await _dbContext.Set<Meet>()
            .Where(x => x.Slug.StartsWith(prefix))
            .Select(x => x.Slug)
            .ToListAsync(cancellationToken);

        // The unique index compares slugs under the database's case-insensitive collation.
        return slugs.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private Task<bool> IsDuplicateAsync(string title, DateOnly startDate, CancellationToken cancellationToken) =>
        _dbContext.Set<Meet>()
        .Where(x => x.Title == title)
        .Where(x => x.StartDate == startDate.ToDateTime(TimeOnly.MinValue))
        .AnyAsync(cancellationToken);
}
