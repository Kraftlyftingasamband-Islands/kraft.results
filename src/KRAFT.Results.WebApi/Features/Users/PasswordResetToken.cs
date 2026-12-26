using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace KRAFT.Results.WebApi.Features.Users;

// The token is the secret in a reset link; only its hash is stored (DOMAIN.md § User, "Password reset links").
internal sealed class PasswordResetToken
{
    private const int TokenBytes = 32;

    private PasswordResetToken(string value)
    {
        Value = value;
    }

    internal string Value { get; }

    internal byte[] Hash => HashOf(Value);

    internal static PasswordResetToken Generate() =>
        new(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes)));

    internal static byte[] HashOf(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
