using System.Globalization;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

internal static class WeightClassLimit
{
    private const decimal Heaviest = 999m;

    // The upper limit of a class by its title: "83" is up to 83 kg, and "83+" has no limit of its own.
    internal static decimal For(string title) =>
        title.EndsWith('+') ? Heaviest : decimal.Parse(title, CultureInfo.InvariantCulture);
}
