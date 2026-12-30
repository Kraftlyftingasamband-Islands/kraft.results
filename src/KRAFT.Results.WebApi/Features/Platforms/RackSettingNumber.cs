using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Platforms;

// A rack height, safety height or block height in centimetres, as loaders read it off the rack (DOMAIN.md § Rack settings).
internal readonly record struct RackSettingNumber
{
    internal const int Min = 1;
    internal const int Max = 99;

    private RackSettingNumber(int value) => Value = value;

    internal int Value { get; }

    internal static Result<RackSettingNumber> Create(int value) =>
        value is >= Min and <= Max ? new RackSettingNumber(value) : WeighInErrors.RackSettingOutOfRange;

    internal static RackSettingNumber FromStored(int value) => new(value);
}
