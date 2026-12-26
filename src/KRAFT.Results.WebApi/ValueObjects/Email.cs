using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.ValueObjects;

internal sealed class Email : ValueObject<string>
{
    // Users.Email is nvarchar(100).
    private const int MaximumLength = 100;

    private Email(string value)
        : base(value.Trim())
    {
    }

    internal static Result<Email> Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new Error("Email.Empty", "Email is empty");
        }

        if (!value.Contains('@', StringComparison.OrdinalIgnoreCase))
        {
            return new Error("Email.NoAtSymbol", "Email must contain '@'");
        }

        if (value[0] == '@' || value[^1] == '@')
        {
            return new Error("Email.Invalid", "Cannot start or end with '@'");
        }

        if (value.Trim().Length > MaximumLength)
        {
            return new Error("Email.TooLong", $"Email cannot be longer than {MaximumLength} characters");
        }

        return new Email(value);
    }
}
