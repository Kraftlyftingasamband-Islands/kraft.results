using System.Buffers.Text;
using System.Security.Cryptography;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The secret in a platform's display links (DOMAIN.md § Displays): 256 random bits, Base64Url. It is stored readable,
// unlike a password reset token, because the meet page shows the links again.
internal sealed record class PlatformDisplayKey
{
    internal const int Length = 43;

    private const int KeyBytes = 32;

    private PlatformDisplayKey(string value) => Value = value;

    internal string Value { get; }

    internal static PlatformDisplayKey Generate() => new(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(KeyBytes)));

    // For keys read from the database or a link; a value of another shape matches no platform.
    internal static PlatformDisplayKey? TryParse(string value) =>
        value.Length == Length && Base64Url.IsValid(value) ? new PlatformDisplayKey(value) : null;

    internal static PlatformDisplayKey FromStored(string value) => new(value);
}
