using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Records;

internal sealed class StandardWeight : ValueObject<decimal>
{
    private const decimal MaxValue = 1500m;
    private const decimal Step = 0.5m;

    private StandardWeight(decimal value)
        : base(value)
    {
    }

    internal static Result<StandardWeight> Create(decimal value)
    {
        if (value is <= 0 or > MaxValue || value % Step != 0)
        {
            return RecordErrors.InvalidStandardWeight;
        }

        return new StandardWeight(value);
    }
}
