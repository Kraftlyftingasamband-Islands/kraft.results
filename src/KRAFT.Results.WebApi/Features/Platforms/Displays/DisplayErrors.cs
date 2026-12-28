using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms.Displays;

internal static class DisplayErrors
{
    // One answer for an unknown, replaced or expired key, so the answer tells nothing about which.
    internal static readonly Error NotFound = new(
        ErrorCodes.DisplaysNotFound,
        "The display link does not work.");
}
