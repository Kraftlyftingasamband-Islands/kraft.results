using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Bans;

internal static class BanPeriodText
{
    internal static string For(AthleteBan ban) => $"{DisplayFormat.Date(ban.From)} – {DisplayFormat.Date(ban.To)}";
}
