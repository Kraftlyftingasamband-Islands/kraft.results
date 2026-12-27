using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// One class's lifters within a group, in the order the API lists them.
internal sealed record class PreparationClass(string Label, IReadOnlyList<PreparationLifter> Lifters)
{
    internal static IReadOnlyList<PreparationClass> Of(IReadOnlyList<PreparationLifter> lifters) =>
        lifters
            .GroupBy(l => l.ClassKey)
            .Select(g => new PreparationClass(g.First().ClassLabel, [.. g]))
            .ToList();
}
