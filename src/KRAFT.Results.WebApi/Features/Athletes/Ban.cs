using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal sealed class Ban
{
    private static readonly DateOnly EarliestDate = new(1900, 1, 1);
    private static readonly DateOnly LatestDate = new(2100, 12, 31);

    // For EF Core
    private Ban()
    {
    }

    public int BanId { get; private set; }

    public int AthleteId { get; private set; }

    public Athlete Athlete { get; private set; } = default!;

    public DateTime FromDate { get; private set; }

    public DateTime ToDate { get; private set; }

    public DateTime CreatedOn { get; private set; }

    // A stored value may carry a time of day, which no ban rule reads.
    public DateOnly From => DateOnly.FromDateTime(FromDate);

    public DateOnly To => DateOnly.FromDateTime(ToDate);

    internal static Result<Ban> Create(int athleteId, DateOnly from, DateOnly to)
    {
        Result period = CheckPeriod(from, to);

        if (period.IsFailure)
        {
            return period.Error;
        }

        Ban ban = new()
        {
            AthleteId = athleteId,
            CreatedOn = DateTime.UtcNow,
        };
        ban.SetPeriod(from, to);

        return ban;
    }

    internal static Result CheckPeriod(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            return BanErrors.FromDateAfterToDate;
        }

        return from < EarliestDate || to > LatestDate
            ? BanErrors.DateOutOfRange
            : Result.Success();
    }

    internal bool HasPeriod(DateOnly from, DateOnly to) => From == from && To == to;

    internal Result Correct(DateOnly from, DateOnly to)
    {
        Result period = CheckPeriod(from, to);

        if (period.IsSuccess)
        {
            SetPeriod(from, to);
        }

        return period;
    }

    private void SetPeriod(DateOnly from, DateOnly to)
    {
        FromDate = from.ToDateTime(TimeOnly.MinValue);
        ToDate = to.ToDateTime(TimeOnly.MinValue);
    }
}
