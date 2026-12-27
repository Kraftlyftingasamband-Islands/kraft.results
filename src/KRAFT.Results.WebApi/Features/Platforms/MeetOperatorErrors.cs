using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class MeetOperatorErrors
{
    internal const string ForbiddenCode = ErrorCodes.MeetOperatorsForbidden;
    internal const string MeetEndedCode = ErrorCodes.MeetOperatorsMeetEnded;

    internal static readonly Error Forbidden = new(
        ForbiddenCode,
        "Only an admin or a meet operator can do this.");

    internal static readonly Error MeetEnded = new(
        MeetEndedCode,
        "A meet operator can no longer act on this meet because it has ended.");
}
