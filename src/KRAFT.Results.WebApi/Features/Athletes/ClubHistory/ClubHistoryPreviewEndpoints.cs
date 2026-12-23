using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Add;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Correct;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Remove;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

// Each preview answers what the matching save would answer, with the number of results that would get another club,
// and changes nothing.
internal static class ClubHistoryPreviewEndpoints
{
    internal const string AddName = "PreviewAddClubHistoryEntry";
    internal const string CorrectName = "PreviewCorrectClubHistoryEntry";
    internal const string RemoveName = "PreviewRemoveClubHistoryEntry";

    internal static RouteGroupBuilder MapClubHistoryPreviewEndpoints(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/clubhistory/preview", static async (
            [FromRoute] string slug,
            [FromQuery] int clubId,
            [FromQuery] DateOnly startDate,
            [FromQuery] bool? hasBoardExemption,
            [FromServices] AddClubHistoryEntryHandler handler,
            CancellationToken cancellationToken) =>
            ToHttpResult(await handler.Preview(slug, new AddClubHistoryEntryCommand(clubId, startDate, hasBoardExemption ?? false), cancellationToken)))
        .WithName(AddName)
        .WithSummary("Previews recording a club switch.")
        .WithDescription("Counts the athlete's results that would get another club if the entry were added. Changes nothing.")
        .WithPreviewResponses();

        endpoints.MapGet("/{slug}/clubhistory/{clubHistoryEntryId:int}/preview", static async (
            [FromRoute] string slug,
            [FromRoute] int clubHistoryEntryId,
            [FromQuery] int clubId,
            [FromQuery] DateOnly startDate,
            [FromServices] CorrectClubHistoryEntryHandler handler,
            CancellationToken cancellationToken) =>
            ToHttpResult(await handler.Preview(slug, clubHistoryEntryId, new CorrectClubHistoryEntryCommand(clubId, startDate), cancellationToken)))
        .WithName(CorrectName)
        .WithSummary("Previews correcting a club history entry.")
        .WithDescription("Counts the athlete's results that would get another club if the entry were corrected. Changes nothing.")
        .WithPreviewResponses();

        endpoints.MapGet("/{slug}/clubhistory/{clubHistoryEntryId:int}/removal-preview", static async (
            [FromRoute] string slug,
            [FromRoute] int clubHistoryEntryId,
            [FromServices] RemoveClubHistoryEntryHandler handler,
            CancellationToken cancellationToken) =>
            ToHttpResult(await handler.Preview(slug, clubHistoryEntryId, cancellationToken)))
        .WithName(RemoveName)
        .WithSummary("Previews removing a club history entry.")
        .WithDescription("Counts the athlete's results that would get another club if the entry were removed. Changes nothing.")
        .WithPreviewResponses();

        return endpoints;
    }

    private static IResult ToHttpResult(Result<ClubHistoryChangePreview> result) =>
        result.Match<IResult>(
            success: preview => TypedResults.Ok(preview),
            failure: ClubHistoryErrorResults.ToHttpResult);

    private static void WithPreviewResponses(this RouteHandlerBuilder builder) =>
        builder
            .Produces<ClubHistoryChangePreview>()
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAuthorization(policy => policy.RequireRole("Admin"));
}
