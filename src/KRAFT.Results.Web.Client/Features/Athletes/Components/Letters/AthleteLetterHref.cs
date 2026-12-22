namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Letters;

internal static class AthleteLetterHref
{
    internal static string For(string letter) => $"/athletes/letter/{Uri.EscapeDataString(letter)}";
}
