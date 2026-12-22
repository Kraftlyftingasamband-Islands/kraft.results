using System.Globalization;

namespace KRAFT.Results.Web.Client.Features.Meets;

// The scope's value in the page address and in the API's scope parameter.
internal static class MeetScopeQuery
{
    internal static MeetScope Parse(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "DOMESTIC" => MeetScope.Domestic,
        "INTERNATIONAL" => MeetScope.International,
        _ => MeetScope.All,
    };

    // Null for All, so the address and the API call leave the parameter out.
    internal static string? ToQueryValue(this MeetScope scope) => scope switch
    {
        MeetScope.Domestic => "domestic",
        MeetScope.International => "international",
        _ => null,
    };

    // Year links keep the scope and drop the search.
    internal static string YearHref(int year, MeetScope scope)
    {
        string path = string.Create(CultureInfo.InvariantCulture, $"/meets/{year}");
        return scope.ToQueryValue() is { } value ? $"{path}?scope={value}" : path;
    }
}
