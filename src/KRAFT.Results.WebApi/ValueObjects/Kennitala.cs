using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.ValueObjects;

// An Icelandic national id: DDMMYY, two digits, a check digit and a century digit.
// The check digit (the ninth) is not validated: Þjóðskrá issues kennitölur without a valid check digit,
// https://www.skra.is/folk/eg-i-thjodskra/um-kennitolur/kennitolur-an-vartolu/
internal sealed class Kennitala : ValueObject<string>
{
    private const int Length = 10;

    private static readonly Error Invalid = new(
        ErrorCodes.KennitalaInvalid,
        "A kennitala is ten digits whose first six and last one form a date of birth.");

    private Kennitala(string value, DateOnly dateOfBirth)
        : base(value)
    {
        DateOfBirth = dateOfBirth;
    }

    public DateOnly DateOfBirth { get; }

    public string Formatted => $"{Value[..6]}-{Value[6..]}";

    // Keeps the digits out of logs and messages that format the object.
    public override string ToString() => nameof(Kennitala);

    internal static Result<Kennitala> Create(string value)
    {
        string trimmed = value.Trim();
        string digits = trimmed.Length == Length + 1 && trimmed[6] == '-'
            ? trimmed.Remove(6, 1)
            : trimmed;

        if (KennitalaDateOfBirth.Read(digits) is not DateOnly dateOfBirth)
        {
            return Invalid;
        }

        if (dateOfBirth > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return Invalid;
        }

        return new Kennitala(digits, dateOfBirth);
    }

    // Values in the database passed Create when they were saved.
    internal static Kennitala FromDatabase(string value) => Create(value).FromResult();
}
