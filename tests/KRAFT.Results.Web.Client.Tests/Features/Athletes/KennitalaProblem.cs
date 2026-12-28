using System.Net.Http.Headers;
using System.Text;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

// The body of a 403 from PUT /athletes/{slug}/kennitala, as captured from the WebApi in
// AthleteKennitalaTests.ReturnsForbidden_WhenCallerIsNeitherAdminNorLinkedUser; the title is the error code.
internal static class KennitalaProblem
{
    internal static HttpContent Forbidden(string code)
    {
        StringContent content = new(
            $$"""{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.4","title":"{{code}}","status":403,"detail":"Refused."}""",
            Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/problem+json");
        return content;
    }
}
