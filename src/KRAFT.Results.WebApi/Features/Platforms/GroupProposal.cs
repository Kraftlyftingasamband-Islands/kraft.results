using System.Globalization;

using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The groups the system proposes for a meet (DOMAIN.md § Groups and platforms). Classes stay whole unless one is larger
// than a group may be; genders are split apart when both have enough lifters for a group of their own.
internal static class GroupProposal
{
    internal const int MaxGroupSize = 14;
    internal const int MaxBenchpressGroupSize = 20;

    // A gender with fewer lifters than this joins the other gender's groups rather than forming a group of its own.
    internal const int MinSingleGenderGroupSize = 6;

    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    // Answers each group's lifters in group order.
    internal static IReadOnlyList<IReadOnlyList<int>> Propose(IReadOnlyCollection<ProposalLifter> lifters, int maxGroupSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxGroupSize, 1);

        List<ProposalLifter> women = [.. lifters.Where(l => l.Gender == Gender.Female)];
        List<ProposalLifter> men = [.. lifters.Where(l => l.Gender != Gender.Female)];

        IEnumerable<List<ProposalLifter>> pools = women.Count >= MinSingleGenderGroupSize && men.Count >= MinSingleGenderGroupSize
            ? [women, men]
            : [[.. lifters]];

        return [.. pools.Where(p => p.Count > 0).SelectMany(p => ProposePool(p, maxGroupSize))];
    }

    private static List<IReadOnlyList<int>> ProposePool(List<ProposalLifter> lifters, int maxGroupSize)
    {
        List<List<int>> units = Units(lifters, maxGroupSize);
        int groupCount = (lifters.Count + maxGroupSize - 1) / maxGroupSize;

        // Whole classes may not fit the fewest groups; each extra group gives more room, and one group per unit always fits.
        while (true)
        {
            int[]? labels = Assign([.. units.Select(u => u.Count)], groupCount, maxGroupSize);

            if (labels is not null)
            {
                return Enumerable.Range(0, groupCount)
                    .Select(g => (IReadOnlyList<int>)units.Where((_, i) => labels[i] == g).SelectMany(u => u).ToList())
                    .ToList();
            }

            groupCount++;
        }
    }

    // The pool's classes in class order, each class larger than a group split into parts of nearly equal size.
    private static List<List<int>> Units(List<ProposalLifter> lifters, int maxGroupSize) =>
        lifters
            .GroupBy(l => l.Class)
            .OrderBy(g => g.Key, LifterClass.Order)
            .SelectMany(g => Split([.. g], maxGroupSize))
            .ToList();

    // Lifters without a current result first, by name, then by the current result, lowest first.
    private static IEnumerable<List<int>> Split(List<ProposalLifter> lifters, int maxGroupSize)
    {
        List<ProposalLifter> ordered = lifters
            .OrderBy(l => l.CurrentResult is not null)
            .ThenBy(l => l.CurrentResult ?? 0m)
            .ThenBy(l => l.Name, IcelandicOrder)
            .ThenBy(l => l.AthleteId)
            .ToList();

        int parts = (ordered.Count + maxGroupSize - 1) / maxGroupSize;
        int taken = 0;

        for (int part = 0; part < parts; part++)
        {
            int size = (ordered.Count / parts) + (part < ordered.Count % parts ? 1 : 0);
            yield return [.. ordered.Skip(taken).Take(size).Select(l => l.AthleteId)];
            taken += size;
        }
    }

    // A dynamic program over the units in order. A state is the sizes of the groups opened so far, numbered by their first
    // unit, and the group of the last unit; per state it keeps the fewest breaks of the order, then the smallest labels.
    // The answer has the smallest spread between the largest and smallest group, then the fewest breaks.
    private static int[]? Assign(int[] unitSizes, int groupCount, int maxGroupSize)
    {
        Dictionary<string, Path> paths = new(StringComparer.Ordinal)
        {
            [string.Empty] = new Path([], -1, 0, []),
        };

        for (int i = 0; i < unitSizes.Length; i++)
        {
            int unitsLeftAfter = unitSizes.Length - i - 1;
            Dictionary<string, Path> next = new(StringComparer.Ordinal);

            foreach (Path path in paths.Values)
            {
                int opened = path.Sizes.Length;

                for (int group = 0; group <= opened && group < groupCount; group++)
                {
                    int size = (group < opened ? path.Sizes[group] : 0) + unitSizes[i];
                    int openedAfter = Math.Max(opened, group + 1);

                    if (size > maxGroupSize || groupCount - openedAfter > unitsLeftAfter)
                    {
                        continue;
                    }

                    int[] sizes = new int[openedAfter];
                    path.Sizes.CopyTo(sizes, 0);
                    sizes[group] = size;

                    Path candidate = new(sizes, group, path.Breaks + (group < path.Last ? 1 : 0), [.. path.Labels, group]);
                    string key = string.Join(',', sizes) + "|" + group.ToString(CultureInfo.InvariantCulture);

                    if (!next.TryGetValue(key, out Path? kept) || candidate.IsBetterThan(kept))
                    {
                        next[key] = candidate;
                    }
                }
            }

            paths = next;
        }

        return paths.Values
            .Where(p => p.Sizes.Length == groupCount)
            .OrderBy(p => p.Sizes.Max() - p.Sizes.Min())
            .ThenBy(p => p.Breaks)
            .ThenBy(p => p, LabelOrder.Instance)
            .FirstOrDefault()
            ?.Labels;
    }

    private sealed record class Path(int[] Sizes, int Last, int Breaks, int[] Labels)
    {
        internal bool IsBetterThan(Path other) =>
            Breaks < other.Breaks || (Breaks == other.Breaks && LabelOrder.Instance.Compare(this, other) < 0);
    }

    private sealed class LabelOrder : IComparer<Path>
    {
        internal static readonly LabelOrder Instance = new();

        public int Compare(Path? x, Path? y)
        {
            ArgumentNullException.ThrowIfNull(x);
            ArgumentNullException.ThrowIfNull(y);

            for (int i = 0; i < Math.Min(x.Labels.Length, y.Labels.Length); i++)
            {
                int compared = x.Labels[i].CompareTo(y.Labels[i]);

                if (compared != 0)
                {
                    return compared;
                }
            }

            return x.Labels.Length.CompareTo(y.Labels.Length);
        }
    }
}
