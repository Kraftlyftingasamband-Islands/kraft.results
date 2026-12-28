using Microsoft.AspNetCore.Http;

namespace Microsoft.Extensions.Hosting;

// Which requests reach a trace. Health checks are left out as noise; reset-password pages and displays because their
// path holds a secret: a password reset token, or a platform's display key.
internal static class TraceFilter
{
    internal const string HealthEndpointPath = "/health";
    internal const string AlivenessEndpointPath = "/alive";
    private const string ResetPasswordPath = "/reset-password";
    private const string DisplaysPath = "/displays";

    internal static bool IsTracedRequest(PathString path) =>
        !path.StartsWithSegments(HealthEndpointPath, StringComparison.InvariantCulture)
        && !path.StartsWithSegments(AlivenessEndpointPath, StringComparison.InvariantCulture)
        && !path.StartsWithSegments(ResetPasswordPath, StringComparison.OrdinalIgnoreCase)
        && !path.StartsWithSegments(DisplaysPath, StringComparison.OrdinalIgnoreCase);

    // The Web host reads a display from the API by its key, which the URL holds.
    internal static bool IsTracedOutgoingRequest(Uri? uri)
    {
        if (uri is null)
        {
            return true;
        }

        string path = uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString;
        return !new PathString(path.StartsWith('/') ? path : $"/{path}").StartsWithSegments(DisplaysPath, StringComparison.OrdinalIgnoreCase);
    }
}
