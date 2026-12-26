using System.Globalization;
using System.Security.Claims;

namespace KRAFT.Results.WebApi.Services;

internal sealed class HttpContextService : IHttpContextService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContextService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public bool IsInRole(string role)
        => _httpContextAccessor.HttpContext?.User is ClaimsPrincipal user && user.IsInRole(role);

    public int? GetUserId()
    {
        string? value = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int userId) ? userId : null;
    }
}
