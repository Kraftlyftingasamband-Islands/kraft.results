using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.Update;

internal sealed class UpdateMeetHandler
{
    private readonly ILogger<UpdateMeetHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;
    private readonly ResultClubSync _resultClubSync;
    private readonly TimeProvider _timeProvider;

    public UpdateMeetHandler(ILogger<UpdateMeetHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService, ResultClubSync resultClubSync, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _resultClubSync = resultClubSync;
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<(Result Result, IReadOnlyList<AgeGroupInUse> GroupsInUse)> Handle(string slug, UpdateMeetCommand command, CancellationToken cancellationToken)
    {
        Result<User> modifierResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (modifierResult.IsFailure)
        {
            return (Result.Failure(modifierResult.Error), []);
        }

        User modifier = modifierResult.FromResult();

        MeetAgeGroups? storedGroups = await _dbContext.Set<Meet>()
            .Where(x => x.Slug == slug)
            .Select(x => (MeetAgeGroups?)x.AgeGroups)
            .FirstOrDefaultAsync(cancellationToken);

        if (storedGroups is null)
        {
            _logger.LogWarning("Meet with slug '{Slug}' was not found", slug);
            return (Result.Failure(MeetErrors.MeetNotFound), []);
        }

        IReadOnlyList<AgeGroupInUse> groupsInUse = [];

        if ((storedGroups.Value & ~command.AgeGroups) == MeetAgeGroups.None)
        {
            // Nothing is removed, so there is no check to guard. A serializable transaction here would range-lock
            // every meet scanned for duplicates and block other requests until the save commits.
            Result unguarded = await UpdateAsync(slug, modifier, command, groupsMayBeRemoved: false, inUse => groupsInUse = inUse, cancellationToken);
            return (unguarded, groupsInUse);
        }

        // Serializable so no lifter can be saved into a removed group between the check and the save.
        Result result = await SerializableTransaction.RunAsync(
            _dbContext,
            MeetErrors.LiftersChanged,
            () => UpdateAsync(slug, modifier, command, groupsMayBeRemoved: true, inUse => groupsInUse = inUse, cancellationToken),
            cancellationToken);

        return (result, groupsInUse);
    }

    private async Task<Result> UpdateAsync(
        string slug,
        User modifier,
        UpdateMeetCommand command,
        bool groupsMayBeRemoved,
        Action<IReadOnlyList<AgeGroupInUse>> reportGroupsInUse,
        CancellationToken cancellationToken)
    {
        Meet? meet = await _dbContext.Set<Meet>()
            .Where(x => x.Slug == slug)
            .FirstOrDefaultAsync(cancellationToken);

        if (meet is null)
        {
            _logger.LogWarning("Meet with slug '{Slug}' was not found", slug);
            return Result.Failure(MeetErrors.MeetNotFound);
        }

        MeetAgeGroups previousGroups = meet.AgeGroups;
        DateTime previousStartDate = meet.StartDate;
        MeetDays previousDays = meet.Days;
        Result applied = await ApplyAsync(meet, modifier, command, cancellationToken);

        if (applied.IsFailure)
        {
            return applied;
        }

        MeetAgeGroups removed = previousGroups & ~meet.AgeGroups;

        if (removed != MeetAgeGroups.None && !groupsMayBeRemoved)
        {
            _logger.LogWarning("Meet '{Slug}' gained age groups while it was being saved", slug);
            return Result.Failure(MeetErrors.LiftersChanged);
        }

        IReadOnlyList<AgeGroupInUse> groupsInUse = await AgeGroupsInUse.FindAsync(_dbContext, meet.MeetId, removed, cancellationToken);
        reportGroupsInUse(groupsInUse);

        if (groupsInUse.Count > 0)
        {
            _logger.LogWarning("Meet '{Slug}' kept its age groups: lifters are in {Groups}", slug, string.Join(", ", groupsInUse.Select(g => g.Group)));
            return Result.Failure(MeetErrors.AgeGroupInUse);
        }

        if (meet.StartDate != previousStartDate)
        {
            await _resultClubSync.SyncMeetAsync(meet, cancellationToken);
        }

        if (meet.Days != previousDays)
        {
            await MoveSessionsAsync(meet, meet.Days.StartDate.DayNumber - previousDays.StartDate.DayNumber, cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // Checks the command and applies it to the tracked meet; nothing is saved here.
    private async Task<Result> ApplyAsync(Meet meet, User modifier, UpdateMeetCommand command, CancellationToken cancellationToken)
    {
        if (await IsDuplicateAsync(meet.Slug, command.Title, command.StartDate, cancellationToken))
        {
            _logger.LogWarning("A meet with the title '{Title}' and start date '{StartDate}' already exists.", command.Title, command.StartDate);
            return Result.Failure(MeetErrors.MeetExists(command.Title, command.StartDate));
        }

        MeetCategory category = (MeetCategory)(command.MeetTypeId ?? 1);

        if (!Enum.IsDefined(category))
        {
            _logger.LogWarning("Meet category {Id} is not a valid MeetCategory value", command.MeetTypeId);
            return Result.Failure(MeetErrors.MeetTypeNotFound);
        }

        return meet.Update(
            modifier,
            category,
            command.Title,
            command.StartDate,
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
    }

    // The sessions move with the meet's start date, and one left outside the meet goes to its nearest day (DOMAIN.md
    // § Schedule). Neither changes their order, so their numbers stay.
    private async Task MoveSessionsAsync(Meet meet, int days, CancellationToken cancellationToken)
    {
        List<LiftingSession> sessions = await _dbContext.Set<LiftingSession>()
            .Where(s => s.MeetId == meet.MeetId)
            .ToListAsync(cancellationToken);
        bool isMoved = false;

        foreach (LiftingSession session in sessions)
        {
            DateOnly day = meet.Days.Nearest(session.Day.AddDays(days));
            isMoved |= day != session.Day;
            session.MoveTo(day);
        }

        if (isMoved)
        {
            meet.TouchSchedule(_timeProvider.GetUtcNow().UtcDateTime);
        }
    }

    private Task<bool> IsDuplicateAsync(string currentSlug, string title, DateOnly startDate, CancellationToken cancellationToken) =>
        _dbContext.Set<Meet>()
        .Where(x => x.Slug != currentSlug)
        .Where(x => x.Title == title)
        .Where(x => x.StartDate == startDate.ToDateTime(TimeOnly.MinValue))
        .AnyAsync(cancellationToken);
}
