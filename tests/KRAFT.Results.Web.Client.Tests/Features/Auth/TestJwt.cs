using System.Text;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

internal static class TestJwt
{
    public static string ExpiringAt(DateTimeOffset expiresAt)
    {
        string header = Encode("{\"alg\":\"none\",\"typ\":\"JWT\"}");
        string payload = Encode($"{{\"unique_name\":\"admin\",\"role\":\"Admin\",\"exp\":{expiresAt.ToUnixTimeSeconds()}}}");

        return $"{header}.{payload}.signature";
    }

    private static string Encode(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
