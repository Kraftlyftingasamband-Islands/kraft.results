using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.SetKennitala;

internal static class SetAthleteKennitalaEndpoint
{
    internal const string Name = "SetAthleteKennitala";

    internal static RouteGroupBuilder MapSetAthleteKennitalaEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/{slug}/kennitala", static async (
            [FromRoute] string slug,
            [FromBody] SetAthleteKennitalaCommand command,
            [FromServices] SetAthleteKennitalaHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<AthleteKennitala> result = await handler.Handle(slug, command, cancellationToken);

            return result.Match(
                success: kennitala => TypedResults.Ok(kennitala),
                failure: KennitalaErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Saves or removes the athlete's kennitala.")
        .WithDescription("Its date must match the athlete's date of birth, and fills it when missing. Once saved, only a global admin can change or remove it. Null removes it.")
        .Produces<AthleteKennitala>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
