using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The table's actions on a running platform (DOMAIN.md § Running a platform). Each saves the platform row, whose row
// version refuses the loser of two actions at once.
internal sealed class LivePlatformCommands(
    ILogger<LivePlatformCommands> logger,
    ResultsDbContext dbContext,
    LivePlatforms platforms,
    IHttpContextService httpContextService,
    ParticipationResultCascade resultCascade,
    TimeProvider timeProvider)
{
    private const short LastRound = LiftingOrder.LastRound;

    // "Stöng tilbúin": starts the lifter's minute and holds the current lifter until the lift is marked.
    public Task<Result> BarReadyAsync(string slug, int number, LiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, _, now) => Task.FromResult(BarReady(live, command, now)), cancellationToken);

    // "Lyfta hafin": stops the lifter's minute.
    public Task<Result> StartLiftAsync(string slug, int number, LiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, _, now) => Task.FromResult(StartLift(live, command, now)), cancellationToken);

    // "Gild" or "Ógild": records the attempt at the weight the lifter was ordered by, as results typed in afterwards are.
    public Task<Result> MarkAsync(string slug, int number, MarkLiftCommand command, CancellationToken cancellationToken) =>
        RunAsync(slug, number, (live, user, now) => MarkAsync(live, command, user, now, cancellationToken), cancellationToken);

    // A weight for a round still ahead, or an opener typed at the table. Refused only when not above zero or when the
    // round is already marked; the IPF rules on changing weights are the table's to apply.
    public Task<Result> RequestWeightAsync(string slug, int number, RequestWeightCommand command, CancellationToken cancellationToken)
    {
        if (command.Round is < LiftingOrder.FirstRound or > LastRound)
        {
            return Task.FromResult<Result>(LivePlatformErrors.RoundUnknown);
        }

        if (command.Weight <= 0)
        {
            return Task.FromResult<Result>(LivePlatformErrors.WeightMustBePositive);
        }

        return RunAsync(slug, number, (live, user, now) => Task.FromResult(RequestWeight(live, command, user, now)), cancellationToken);
    }

    private static Result BarReady(LivePlatform live, LiftCommand command, DateTime now)
    {
        Result<RoundEntry> current = live.Current(command.ParticipationId, command.Discipline, command.Round);

        if (current.IsFailure)
        {
            return current.Error;
        }

        live.Platform.BarReady(live.Order.CurrentSlot!, now);
        return Result.Success();
    }

    private static Result StartLift(LivePlatform live, LiftCommand command, DateTime now)
    {
        Result<RoundEntry> current = live.Current(command.ParticipationId, command.Discipline, command.Round);

        return current.IsFailure ? current.Error : live.Platform.StartLift(live.Order.CurrentSlot!, now);
    }

    private static Result RequestWeight(LivePlatform live, RequestWeightCommand command, User user, DateTime now)
    {
        if (!live.Disciplines.Contains(command.Discipline))
        {
            return LivePlatformErrors.LiftNotContested;
        }

        if (live.Find(command.ParticipationId) is not Participation participation)
        {
            return PreparationErrors.LifterNotFound;
        }

        if (participation.Attempts.Any(a => a.Discipline == command.Discipline && a.Round == command.Round))
        {
            return LivePlatformErrors.RoundAlreadyMarked;
        }

        participation.RequestWeight(command.Discipline, command.Round, command.Weight, user.Username, now);
        live.Platform.Touch(now);
        return Result.Success();
    }

    private async Task<Result> MarkAsync(LivePlatform live, MarkLiftCommand command, User user, DateTime now, CancellationToken cancellationToken)
    {
        Result<RoundEntry> currentResult = live.Current(command.ParticipationId, command.Discipline, command.Round);

        if (currentResult.IsFailure)
        {
            return currentResult.Error;
        }

        RoundEntry current = currentResult.FromResult();
        Participation participation = live.Find(command.ParticipationId)!;

        // The weight IPF gave becomes the round's requested weight, so it shows what was loaded.
        if (current.IsGiven)
        {
            participation.RequestWeight(command.Discipline, command.Round, current.Weight, user.Username, now);
        }

        ResultInputs inputs = await resultCascade.ResolveInputsAsync(participation.MeetId, participation.AthleteId, cancellationToken);
        Result recorded = participation.RecordAttempt(command.Discipline, command.Round, current.Weight, command.Good, user.Username, inputs, judgedAt: now);

        if (recorded.IsFailure)
        {
            return recorded;
        }

        live.Platform.Marked(now);
        return Result.Success();
    }

    private async Task<Result> RunAsync(
        string slug,
        int number,
        Func<LivePlatform, User, DateTime, Task<Result>> action,
        CancellationToken cancellationToken)
    {
        Result<LivePlatformKey> key = await platforms.FindAsync(slug, number, cancellationToken);

        if (key.IsFailure)
        {
            return key.Error;
        }

        Result<User> userResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (userResult.IsFailure)
        {
            return userResult.Error;
        }

        LivePlatform live = await platforms.LoadAsync(key.FromResult(), track: true, cancellationToken);
        Result result = await action(live, userResult.FromResult(), timeProvider.GetUtcNow().UtcDateTime);

        if (result.IsFailure)
        {
            return result;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return LivePlatformErrors.Changed;
        }

        logger.LogInformation("Platform {PlatformId} of meet {MeetId} changed", live.Platform.PlatformId, live.Key.Meet.MeetId);
        return Result.Success();
    }
}
