namespace KRAFT.Results.WebApi.Features.Eras;

internal sealed class NewEra
{
    private const int MaxSlugLength = 50;

    internal NewEra(string title, string slug, DateOnly startDate, DateOnly endDate)
    {
        ThrowIfInvalidTitle(title, nameof(title));
        MigrationText.ThrowIfBlankOrTooLong(slug, MaxSlugLength, nameof(slug));

        if (endDate <= startDate)
        {
            throw new ArgumentException($"The end date {endDate:O} is not after the start date {startDate:O}.", nameof(endDate));
        }

        Title = title;
        Slug = slug;
        StartDate = startDate;
        EndDate = endDate;
    }

    internal string Title { get; }

    internal string Slug { get; }

    internal DateOnly StartDate { get; }

    internal DateOnly EndDate { get; }

    internal static void ThrowIfInvalidTitle(string title, string parameterName)
    {
        const int maxTitleLength = 50;

        MigrationText.ThrowIfBlankOrTooLong(title, maxTitleLength, parameterName);
    }
}
