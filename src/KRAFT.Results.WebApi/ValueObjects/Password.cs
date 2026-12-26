using System.Security.Cryptography;

using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.ValueObjects;

internal sealed class Password : ValueObject<string>
{
    private const char Separator = '.';
    private const int SaltSize = 16; // 128 bits
    private const int HashSize = 32; // 256 bits
    private const int Iterations = 100_000;
    private const int MinimumLength = 8;

    private static readonly HashAlgorithmName Algorithm = HashAlgorithmName.SHA512;

    private static readonly Error Empty = new("Password.Empty", "Password cannot be empty");

    private Password(string password)
        : base(password)
    {
    }

    internal bool IsHashed
    {
        get
        {
            string[] parts = Value.Split(Separator, 2);
            if (parts.Length != 2)
            {
                return false;
            }

            if (parts[0].Length != SaltSize * 2 || parts[1].Length != HashSize * 2)
            {
                return false;
            }

            try
            {
                Convert.FromHexString(parts[0]);
                Convert.FromHexString(parts[1]);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }

    internal static Password Parse(string value) => new(value);

    internal static Result<Password> Hash(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Empty;
        }

        if (value.Length < MinimumLength)
        {
            return new Error("Password.TooShort", $"Password must be at least {MinimumLength} characters");
        }

        return HashValue(value);
    }

    // A stored password predates the length rule, so hashing it must not refuse a short one.
    internal static Result<Password> HashStored(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Empty;
        }

        return HashValue(value);
    }

    internal bool Verify(string unhashedPassword)
    {
        string[] parts = Value.Split(Separator, 2);

        if (parts.Length != 2)
        {
            return false;
        }

        byte[] salt = Convert.FromHexString(parts[0]);
        byte[] hash = Convert.FromHexString(parts[1]);
        byte[] input = Rfc2898DeriveBytes.Pbkdf2(unhashedPassword, salt, Iterations, Algorithm, hash.Length);

        return CryptographicOperations.FixedTimeEquals(hash, input);
    }

    private static Password HashValue(string value)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(value, salt, Iterations, Algorithm, HashSize);

        return new Password($"{Convert.ToHexString(salt)}{Separator}{Convert.ToHexString(hash)}");
    }
}
