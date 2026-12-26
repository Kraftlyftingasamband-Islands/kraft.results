using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Header;

namespace KRAFT.Results.Web.Client.Components;

// What a shared link or a search result shows of a page. Every value is one the page itself shows a signed-out visitor.
public sealed record LinkPreview(string Title, string Description, Uri Url, Uri Image)
{
    private const string SiteLogoPath = "images/kraft-logo.png";

    // A visitor sees nothing of an unpublished meet's results, so it gets no preview.
    public static LinkPreview? ForMeet(MeetDetails meet, Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(meet);

        return meet.PublishedResults
            ? new LinkPreview(meet.Title, MeetWhereLine.For(meet), new Uri(baseUri, $"meets/{meet.Slug}"), new Uri(baseUri, SiteLogoPath))
            : null;
    }

    public static LinkPreview ForAthlete(AthleteDetails athlete, Uri baseUri, string imageHost)
    {
        ArgumentNullException.ThrowIfNull(athlete);

        return new LinkPreview(
            athlete.Name,
            string.IsNullOrWhiteSpace(athlete.Club) ? "Keppandi í kraftlyftingum." : $"Keppandi í kraftlyftingum, {athlete.Club}.",
            new Uri(baseUri, $"athletes/{athlete.Slug}"),
            ImageOrLogo(LegacyImage.Src(imageHost, athlete.ProfileImageFilename, LegacyImage.AthletePhotoLarge), baseUri));
    }

    public static LinkPreview ForClub(ClubDetails club, int? year, Uri baseUri, string imageHost)
    {
        ArgumentNullException.ThrowIfNull(club);

        return new LinkPreview(
            club.FullTitle,
            club.FullTitle,
            new Uri(baseUri, year is int y ? $"teams/{club.Slug}/{y}" : $"teams/{club.Slug}"),
            ImageOrLogo(LegacyImage.Src(imageHost, club.LogoImageFilename, LegacyImage.ClubLogoLarge), baseUri));
    }

    // A link preview needs an absolute image address; anything else falls back to the site logo.
    private static Uri ImageOrLogo(string? src, Uri baseUri) =>
        Uri.TryCreate(src, UriKind.Absolute, out Uri? image) ? image : new Uri(baseUri, SiteLogoPath);
}
