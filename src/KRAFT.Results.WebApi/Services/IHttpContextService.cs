namespace KRAFT.Results.WebApi.Services;

internal interface IHttpContextService
{
    int? GetUserId();

    bool IsInRole(string role);
}
