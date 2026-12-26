using Microsoft.AspNetCore.Components;

namespace KRAFT.Results.Web.Client.Features.Auth;

// Captured from the initial HTTP request and persisted into the interactive circuit, where no HttpContext is available.
public sealed class VisitorAddress
{
    [PersistentState]
    public string? Value { get; set; }
}
