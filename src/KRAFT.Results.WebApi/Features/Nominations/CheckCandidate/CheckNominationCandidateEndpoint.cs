using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.CheckCandidate;

internal static class CheckNominationCandidateEndpoint
{
    internal const string Name = "CheckNominationCandidate";

    internal static RouteGroupBuilder MapCheckNominationCandidateEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/check", static async (
            [FromRoute] string slug,
            [FromQuery] string athlete,
            [FromServices] CheckNominationCandidateHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<NominationCandidateCheck> result = await handler.Handle(slug, athlete, cancellationToken);

            return result.Match(
                success: check => TypedResults.Ok(check),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Checks whether a global admin may register a lifter for a meet, and offers the classes.")
        .WithDescription("Global admins only. Lists every rule the lifter fails except a missing kennitala, and whether the board's exemption would cover them.")
        .Produces<NominationCandidateCheck>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
