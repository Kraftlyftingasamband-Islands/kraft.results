using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.CorrectLot;

// Corrects one lifter's lot number, as after a draw on paper. A number another lifter of the meet holds is refused.
internal sealed class CorrectLotNumberHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, string athleteSlug, CorrectLotNumberCommand command, CancellationToken cancellationToken)
    {
        Result<LotNumber> lotResult = LotNumber.Create(command.LotNo);

        if (lotResult.IsFailure)
        {
            return lotResult.Error;
        }

        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        LotNumber lot = lotResult.FromResult();

        int? athleteId = await dbContext.Set<Athlete>()
            .Where(a => a.Slug == athleteSlug)
            .Select(a => (int?)a.AthleteId)
            .FirstOrDefaultAsync(cancellationToken);

        if (athleteId is null)
        {
            return PreparationErrors.LifterNotFound;
        }

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.LotNumberTaken,
            async () =>
            {
                PreparationEntities entities = await PreparationEntities.LoadAsync(dbContext, meet.MeetId, [athleteId.Value], cancellationToken);

                if (!entities.Holds(athleteId.Value))
                {
                    return PreparationErrors.LifterNotFound;
                }

                bool taken = await dbContext.ActiveNominations()
                        .AnyAsync(n => n.MeetId == meet.MeetId && n.AthleteId != athleteId && n.LotNo == lot.Value, cancellationToken)
                    || await dbContext.Set<Participation>()
                        .AnyAsync(p => p.MeetId == meet.MeetId && p.AthleteId != athleteId && p.LotNo == lot.Value, cancellationToken);

                if (taken)
                {
                    return PreparationErrors.LotNumberTaken;
                }

                entities.AssignLot(athleteId.Value, lot);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
