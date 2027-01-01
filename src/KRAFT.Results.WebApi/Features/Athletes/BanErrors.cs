using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal static class BanErrors
{
    internal const string NotFoundCode = "Bans.NotFound";

    internal static Error NotFound => new(
        NotFoundCode,
        "Ban not found.");

    internal static Error FromDateAfterToDate => new(
        ErrorCodes.BansFromDateAfterToDate,
        "From date cannot be after to date.");

    internal static Error DateOutOfRange => new(
        ErrorCodes.BansDateOutOfRange,
        "Dates must be between 1900-01-01 and 2100-12-31.");

    internal static Error Duplicate => new(
        ErrorCodes.BansDuplicate,
        "The athlete already has a ban for that period.");
}
