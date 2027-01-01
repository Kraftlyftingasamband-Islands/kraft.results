using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Eras;

internal sealed class NewWeightClass
{
    private const int MaxTitleLength = 50;
    private const int MaxSlugLength = 20;
    private const int LimitDecimals = 2;

    internal NewWeightClass(Gender gender, string title, string slug, decimal lowerLimit, decimal upperLimit, bool juniorsOnly)
    {
        ArgumentNullException.ThrowIfNull(gender);
        MigrationText.ThrowIfBlankOrTooLong(title, MaxTitleLength, nameof(title));
        MigrationText.ThrowIfBlankOrTooLong(slug, MaxSlugLength, nameof(slug));
        ThrowIfTooPrecise(lowerLimit, nameof(lowerLimit));
        ThrowIfTooPrecise(upperLimit, nameof(upperLimit));

        if (upperLimit <= lowerLimit)
        {
            throw new ArgumentException($"The upper limit of weight class '{slug}' is not above its lower limit.", nameof(upperLimit));
        }

        Gender = gender;
        Title = title;
        Slug = slug;
        LowerLimit = lowerLimit;
        UpperLimit = upperLimit;
        JuniorsOnly = juniorsOnly;
    }

    internal Gender Gender { get; }

    internal string Title { get; }

    internal string Slug { get; }

    internal decimal LowerLimit { get; }

    internal decimal UpperLimit { get; }

    internal bool JuniorsOnly { get; }

    internal bool IsSameClassAs(NewWeightClass other) =>
        Gender.Value == other.Gender.Value
        && JuniorsOnly == other.JuniorsOnly
        && LowerLimit == other.LowerLimit
        && UpperLimit == other.UpperLimit;

    private static void ThrowIfTooPrecise(decimal limit, string parameterName)
    {
        if (decimal.Round(limit, LimitDecimals) != limit)
        {
            throw new ArgumentException($"A weight class limit has more than {LimitDecimals} decimals.", parameterName);
        }
    }
}
