using System.Security.Cryptography;

using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.DrawLots;

// "Draga rásnúmer": every lifter of the meet gets a number from 1 to the number of lifters, drawn without bias.
internal sealed class DrawLotsHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();

        if (meet.IsRegistrationOpenOn(DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)))
        {
            return PreparationErrors.RegistrationOpen;
        }

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                if (await LotDraw.IsLockedAsync(dbContext, meet.MeetId, cancellationToken))
                {
                    return PreparationErrors.LotsLocked;
                }

                // Cleared first so the unique index never sees two registrations with one number while they swap.
                await dbContext.ActiveNominations()
                    .Where(n => n.MeetId == meet.MeetId && n.LotNo != null)
                    .ExecuteUpdateAsync(n => n.SetProperty(x => x.LotNo, (int?)null), cancellationToken);

                PreparationEntities entities = await PreparationEntities.LoadAsync(dbContext, meet.MeetId, athleteIds: null, cancellationToken);
                List<int> athleteIds = [.. entities.AthleteIds];
                int[] numbers = [.. Enumerable.Range(1, athleteIds.Count)];
                RandomNumberGenerator.Shuffle(numbers.AsSpan());

                for (int i = 0; i < athleteIds.Count; i++)
                {
                    entities.AssignLot(athleteIds[i], LotNumber.FromStored(numbers[i]));
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
