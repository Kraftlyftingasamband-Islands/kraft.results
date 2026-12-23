using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.GetParticipationWeightCategory;

internal static class GetParticipationWeightCategoryEndpoint
{
    internal const string Name = "GetParticipationWeightCategory";

    internal static RouteGroupBuilder MapGetParticipationWeightCategoryEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{meetId:int}/participations/{participationId:int}/weight-category", static async (
            [FromRoute] int meetId,
            [FromRoute] int participationId,
            [FromQuery] decimal bodyWeight,
            [FromQuery] string? ageCategorySlug,
            [FromServices] GetParticipationWeightCategoryHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<ParticipationWeightCategory> result = await handler.Handle(
                meetId,
                participationId,
                bodyWeight,
                ageCategorySlug,
                cancellationToken);

            return result.Match<IResult>(
                success: weightCategory => TypedResults.Ok(weightCategory),
                failure: error => error.Code switch
                {
                    MeetErrors.ParticipationNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    MeetErrors.AgeCategoryNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Gets the weight class a participation update would set.")
        .WithDescription("Returns the weight class that updating the participation to the given body weight and age category would set. Changes nothing.")
        .Produces<ParticipationWeightCategory>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
