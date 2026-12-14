using System.Data;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Participations.ComputePlaces;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Meets.RemoveParticipant;

internal sealed class RemoveParticipantHandler
{
    private readonly ILogger<RemoveParticipantHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly RecordComputationChannel _recordComputationChannel;
    private readonly PlaceComputationService _placeComputationService;

    public RemoveParticipantHandler(
        ILogger<RemoveParticipantHandler> logger,
        ResultsDbContext dbContext,
        RecordComputationChannel recordComputationChannel,
        PlaceComputationService placeComputationService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _recordComputationChannel = recordComputationChannel;
        _placeComputationService = placeComputationService;
    }

    public async Task<Result> Handle(int meetId, int participationId, CancellationToken cancellationToken)
    {
        Participation? participation = await _dbContext.Set<Participation>()
            .Include(p => p.Attempts)
            .Include(p => p.Meet)
            .Where(p => p.ParticipationId == participationId)
            .Where(p => p.MeetId == meetId)
            .FirstOrDefaultAsync(cancellationToken);

        if (participation is null)
        {
            _logger.LogWarning("Participation {ParticipationId} in meet {MeetId} was not found", participationId, meetId);
            return Result.Failure(MeetErrors.ParticipationNotFound);
        }

        int groupMeetId = participation.MeetId;
        int groupWeightCategoryId = participation.WeightCategoryId;
        int groupAgeCategoryId = participation.AgeCategoryId;
        bool calcPlaces = participation.Meet.CalcPlaces;

        List<int> attemptIds = participation.Attempts
            .Select(a => a.AttemptId)
            .ToList();

        List<SlotKey> affectedSlots = [];

        IExecutionStrategy strategy = _dbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead,
                    cancellationToken);

            // Under the lock the worker cannot add a record for these attempts between this read and the delete.
            await RecordWriteLock.AcquireAsync(_dbContext, cancellationToken);

            List<Record> referencingRecords = await _dbContext.Set<Record>()
                .Where(r => r.AttemptId != null)
                .Where(r => attemptIds.Contains(r.AttemptId!.Value))
                .ToListAsync(cancellationToken);

            affectedSlots = referencingRecords
                .Select(r => new SlotKey(r.EraId, r.AgeCategoryId, r.WeightCategoryId, r.RecordCategoryId, r.IsRaw))
                .Distinct()
                .ToList();

            _dbContext.Set<Record>().RemoveRange(referencingRecords);
            await _dbContext.SaveChangesAsync(cancellationToken);

            _dbContext.Set<Participation>().Remove(participation);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _placeComputationService.RecomputeGroupAsync(
                groupMeetId,
                groupWeightCategoryId,
                groupAgeCategoryId,
                calcPlaces,
                cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        });

        // The deletion is committed, so the rebuild is enqueued even when the caller has gone away.
        await _recordComputationChannel.WriteAsync(affectedSlots, CancellationToken.None);

        _logger.LogInformation("Removed participation {ParticipationId} from meet {MeetId}", participationId, meetId);

        return Result.Success();
    }
}
