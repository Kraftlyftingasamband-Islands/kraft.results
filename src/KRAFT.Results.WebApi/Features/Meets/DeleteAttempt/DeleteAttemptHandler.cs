using System.Data;

using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KRAFT.Results.WebApi.Features.Meets.DeleteAttempt;

internal sealed class DeleteAttemptHandler
{
    private readonly ILogger<DeleteAttemptHandler> _logger;
    private readonly ResultsDbContext _dbContext;
    private readonly ParticipationResultCascade _resultCascade;
    private readonly CommittedResultCascade _committedResultCascade;

    public DeleteAttemptHandler(
        ILogger<DeleteAttemptHandler> logger,
        ResultsDbContext dbContext,
        ParticipationResultCascade resultCascade,
        CommittedResultCascade committedResultCascade)
    {
        _logger = logger;
        _dbContext = dbContext;
        _resultCascade = resultCascade;
        _committedResultCascade = committedResultCascade;
    }

    public async Task<Result> Handle(
        int meetId,
        int participationId,
        Discipline discipline,
        short round,
        CancellationToken cancellationToken)
    {
        Result<AttemptSlot> slotResult = AttemptSlot.Create(discipline, round);
        if (slotResult.IsFailure)
        {
            return Result.Failure(slotResult.Error);
        }

        AttemptSlot slot = slotResult.FromResult();

        Participation? participation = await _dbContext.Set<Participation>()
            .Include(p => p.Attempts)
            .Where(p => p.ParticipationId == participationId)
            .Where(p => p.MeetId == meetId)
            .FirstOrDefaultAsync(cancellationToken);

        if (participation is null)
        {
            _logger.LogWarning("Participation {ParticipationId} in meet {MeetId} was not found", participationId, meetId);
            return MeetErrors.ParticipationNotFound;
        }

        Attempt? attempt = participation.Attempts
            .Where(a => a.Discipline == slot.Discipline)
            .FirstOrDefault(a => a.Round == slot.Round);

        if (attempt is null)
        {
            return Result.Success();
        }

        ResultInputs inputs = await _resultCascade.ResolveInputsAsync(
            participation.MeetId,
            participation.AthleteId,
            cancellationToken);

        int attemptId = attempt.AttemptId;
        List<SlotKey> revokedSlots = [];

        IExecutionStrategy strategy = _dbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead,
                    cancellationToken);

            // Under the lock the worker cannot add a record for this attempt between this read and the delete.
            await RecordWriteLock.AcquireAsync(_dbContext, cancellationToken);

            List<Record> referencingRecords = await _dbContext.Set<Record>()
                .Where(r => r.AttemptId == attemptId)
                .ToListAsync(cancellationToken);

            revokedSlots = referencingRecords
                .Select(r => new SlotKey(r.EraId, r.AgeCategoryId, r.WeightCategoryId, r.RecordCategoryId, r.IsRaw))
                .Distinct()
                .ToList();

            _dbContext.Set<Record>().RemoveRange(referencingRecords);
            await _dbContext.SaveChangesAsync(cancellationToken);

            participation.RemoveAttempt(attempt, inputs);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        });

        await _committedResultCascade.RunAsync(
            CascadeScope.Participation(participation.ParticipationId).AlsoRevoking(revokedSlots));

        _logger.LogInformation(
            "Deleted attempt for participation {ParticipationId} in meet {MeetId}: {Discipline} round {Round}",
            participationId,
            meetId,
            slot.Discipline,
            slot.Round);

        return Result.Success();
    }
}
