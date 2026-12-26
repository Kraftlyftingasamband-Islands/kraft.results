using System.Buffers;

namespace KRAFT.Results.Web.Client.Components;

// Images on the legacy image host. Only the variants its cache holds can be served, and the
// parameter order is load-bearing. See DOMAIN.md § Legacy Image Host for the full table.
public static class LegacyImage
{
    public const string AthletePhotoSmall = "?width=64&height=64&crop=auto";
    public const string AthletePhotoLarge = "?width=300&height=200&crop=auto";
    public const string ClubLogoSmall = "?width=64&height=64&crop=auto";
    public const string ClubLogoLarge = "?width=128&height=128";

    private static readonly SearchValues<char> UnservableCharacters = SearchValues.Create("/\\:?#, %");

    // The img src of a file on the image host, or null when the filename cannot name one.
    public static string? Src(string imageHost, string? filename, string variant) =>
        string.IsNullOrEmpty(filename) || filename.AsSpan().ContainsAny(UnservableCharacters)
            ? null
            : $"{imageHost}/{filename}{variant}";
}
