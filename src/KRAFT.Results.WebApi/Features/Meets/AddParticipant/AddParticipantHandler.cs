using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.AddParticipant;

internal sealed class AddParticipantHandler
{
    private readonly ILogger<AddParticipantHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly IHttpContextService _httpContextService;
    private readonly ParticipantAdmission _admission;
    private readonly TimeProvider _timeProvider;

    public AddParticipantHandler(ILogger<AddParticipantHandler> logger, ResultsDbContext dbContext, IHttpContextService httpContextService, ParticipantAdmission admission, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _admission = admission;
        _logger = logger;
        _dbContext = dbContext;
        _httpContextService = httpContextService;
    }

    public async Task<Result<int>> Handle(int meetId, AddParticipantCommand command, CancellationToken cancellationToken)
    {
        Result<User> creatorResult = await _dbContext.GetUserAsync(_httpContextService, cancellationToken);

        if (creatorResult.IsFailure)
        {
            return new Result<int>(creatorResult.Error);
        }

        User creator = creatorResult.FromResult();

        Meet? meet = await _dbContext.Set<Meet>()
            .Where(m => EF.Property<int>(m, "MeetId") == meetId)
            .FirstOrDefaultAsync(cancellationToken);

        if (meet is null)
        {
            _logger.LogWarning("Meet with Id {MeetId} was not found", meetId);
            return new Result<int>(MeetErrors.MeetNotFound);
        }

        Result<MeetOperatorAccess> accessResult = MeetOperatorAccess.ForMeet(_httpContextService, meet.Days, _timeProvider);

        if (accessResult.IsFailure)
        {
            return new Result<int>(accessResult.Error);
        }

        MeetOperatorAccess access = accessResult.FromResult();

        if (!access.IsAdmin && meet.IsInternational)
        {
            _logger.LogWarning("Meet operator {Username} attempted to add a participant to international meet {MeetId}", creator.Username, meetId);
            return new Result<int>(MeetOperatorErrors.Forbidden);
        }

        Athlete? athlete = await _dbContext.Set<Athlete>()
            .Include(a => a.ClubHistory)
            .FirstOrDefaultAsync(a => a.Slug == command.AthleteSlug, cancellationToken);

        if (athlete is null)
        {
            _logger.LogWarning("Athlete with slug {AthleteSlug} was not found", command.AthleteSlug);
            return new Result<int>(AthleteErrors.AthleteNotFound);
        }

        if (command.AgeCategorySlug is not null && command.AgeCategorySlug.Length > AgeCategory.SlugMaxLength)
        {
            return new Result<int>(MeetErrors.AgeCategorySlugTooLong);
        }

        bool alreadyRegistered = await _dbContext.Set<Participation>()
            .AnyAsync(p => p.MeetId == meetId && p.AthleteId == athlete.AthleteId, cancellationToken);

        if (alreadyRegistered)
        {
            _logger.LogWarning("Athlete {AthleteId} is already registered in meet {MeetId}", athlete.AthleteId, meetId);
            return new Result<int>(MeetErrors.AthleteAlreadyRegistered);
        }

        Nomination? nomination = await _dbContext.ActiveNominations()
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.MeetId == meetId && n.AthleteId == athlete.AthleteId, cancellationToken);

        // A meet operator weighs in registered lifters only; adding anyone else stays with admins (DOMAIN.md § User).
        if (!access.IsAdmin && nomination is null)
        {
            _logger.LogWarning("Meet operator {Username} attempted to add athlete {AthleteId} without an active registration to meet {MeetId}", creator.Username, athlete.AthleteId, meetId);
            return new Result<int>(MeetOperatorErrors.Forbidden);
        }

        Result<Participation> participationResult = await _admission.AdmitAsync(
            meet,
            athlete,
            nomination,
            command.BodyWeight,
            command.AgeCategorySlug,
            creator,
            cancellationToken);

        if (participationResult.IsFailure)
        {
            return new Result<int>(participationResult.Error);
        }

        Participation participation = participationResult.FromResult();

        if (!await _admission.SaveAsync(participation, nomination, settings: null, cancellationToken))
        {
            return new Result<int>(MeetErrors.AthleteAlreadyRegistered);
        }

        _logger.LogInformation("Added athlete {AthleteSlug} to meet {MeetId} with participation {ParticipationId}", command.AthleteSlug, meetId, participation.ParticipationId);

        return participation.ParticipationId;
    }
}
