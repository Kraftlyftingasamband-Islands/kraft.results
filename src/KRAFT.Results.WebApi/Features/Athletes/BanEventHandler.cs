using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Participations.ComputePlaces;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal sealed class BanEventHandler(
    ResultsDbContext dbContext,
    PlaceComputationService placeComputationService,
    RecordSlotResolver recordSlotResolver,
    RecordComputationChannel recordComputationChannel,
    ILogger<BanEventHandler> logger) : IDomainEventHandler<BanAddedEvent>, IDomainEventHandler<BanRemovedEvent>
{
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly PlaceComputationService _placeComputationService = placeComputationService;
    private readonly RecordSlotResolver _recordSlotResolver = recordSlotResolver;
    private readonly RecordComputationChannel _recordComputationChannel = recordComputationChannel;
    private readonly ILogger<BanEventHandler> _logger = logger;

    public async Task HandleAsync(BanAddedEvent domainEvent, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Processing BanAddedEvent for athlete {AthleteId}, ban period {FromDate} to {ToDate}",
            domainEvent.AthleteId,
            domainEvent.FromDate,
            domainEvent.ToDate);

        await HandleBanEventAsync(
            domainEvent.AthleteId,
            domainEvent.FromDate,
            domainEvent.ToDate,
            cancellationToken);
    }

    public async Task HandleAsync(BanRemovedEvent domainEvent, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Processing BanRemovedEvent for athlete {AthleteId}, ban period {FromDate} to {ToDate}",
            domainEvent.AthleteId,
            domainEvent.FromDate,
            domainEvent.ToDate);

        await HandleBanEventAsync(
            domainEvent.AthleteId,
            domainEvent.FromDate,
            domainEvent.ToDate,
            cancellationToken);
    }

    public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent is BanAddedEvent banAddedEvent)
        {
            return HandleAsync(banAddedEvent, cancellationToken);
        }

        if (domainEvent is BanRemovedEvent banRemovedEvent)
        {
            return HandleAsync(banRemovedEvent, cancellationToken);
        }

        return Task.CompletedTask;
    }

    private async Task HandleBanEventAsync(
        int athleteId,
        DateTime fromDate,
        DateTime toDate,
        CancellationToken cancellationToken)
    {
        List<Participation> affectedParticipations = await _dbContext.Set<Participation>()
            .Include(p => p.Meet)
            .Include(p => p.Athlete)
                .ThenInclude(a => a.Bans)
            .Include(p => p.Attempts)
            .Include(p => p.AgeCategory)
            .AsSingleQuery()
            .Where(p => p.AthleteId == athleteId)
            .Where(p => p.Meet.StartDate >= fromDate)
            .Where(p => p.Meet.StartDate <= toDate)
            .Where(p => p.Attempts.Any())
            .ToListAsync(cancellationToken);

        if (affectedParticipations.Count == 0)
        {
            _logger.LogInformation(
                "No affected participations found for athlete {AthleteId} in ban period {FromDate} to {ToDate}",
                athleteId,
                fromDate,
                toDate);
            return;
        }

        foreach (Participation participation in affectedParticipations)
        {
            participation.RecalculateTotals();

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _placeComputationService.ComputePlacesAsync(participation, cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        List<int> participationIds = affectedParticipations
            .Select(p => p.ParticipationId)
            .ToList();

        IReadOnlyCollection<SlotKey> affectedSlots =
            await _recordSlotResolver.ResolveAffectedSlotsAsync(participationIds, cancellationToken);

        await _recordComputationChannel.WriteAsync(affectedSlots, cancellationToken);
    }
}
