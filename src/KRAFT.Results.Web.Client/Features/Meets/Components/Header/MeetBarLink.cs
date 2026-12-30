using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets.Components.Header;

// One link of the meet bar. Platform holds the number of a "Pallur" link.
internal sealed record class MeetBarLink(MeetBarPage Page, string Label, string Href, int? Platform = null)
{
    // The links the answer gives, in the bar's order; "Mótssíða" only when another link is there.
    internal static IReadOnlyList<MeetBarLink> For(string slug, MeetManagement management)
    {
        string meet = $"/meets/{Uri.EscapeDataString(slug)}";
        List<MeetBarLink> links = [];

        if (management.ShowsRegistrations)
        {
            links.Add(new(MeetBarPage.Registrations, "Skráningar", $"{meet}/registrations"));
        }

        if (management.ShowsPreparation)
        {
            links.Add(new(MeetBarPage.Preparation, "Holl og tímar", $"{meet}/prepare"));
            links.Add(new(MeetBarPage.WeighIn, "Vigtun", $"{meet}/weigh-in"));
        }

        if (management.ShowsRacks)
        {
            links.Add(new(MeetBarPage.Racks, "Statíf", $"{meet}/racks"));
        }

        links.AddRange(management.Platforms.Select(n => new MeetBarLink(MeetBarPage.Platform, $"Pallur {n}", $"{meet}/platforms/{n}", n)));

        if (management.ShowsResultsEntry)
        {
            links.Add(new(MeetBarPage.ResultsEntry, "Skrá úrslit", $"{meet}/results"));
        }

        if (management.ShowsEdit)
        {
            links.Add(new(MeetBarPage.Edit, "Breyta", $"{meet}/edit"));
        }

        return links.Count == 0 ? [] : [MeetPage(slug), .. links];
    }

    internal static MeetBarLink MeetPage(string slug) => new(MeetBarPage.Meet, "Mótssíða", $"/meets/{Uri.EscapeDataString(slug)}");

    internal bool IsCurrent(MeetBarPage page, int? platform) => Page == page && Platform == platform;
}
