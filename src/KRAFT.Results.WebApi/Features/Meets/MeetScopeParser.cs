namespace KRAFT.Results.WebApi.Features.Meets;

internal static class MeetScopeParser
{
    // An unknown value means no narrowing rather than a 400, so an old or hand-edited address still loads.
    internal static MeetScope Parse(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "DOMESTIC" => MeetScope.Domestic,
        "INTERNATIONAL" => MeetScope.International,
        _ => MeetScope.All,
    };
}
