namespace KRAFT.Results.Web.Client.Features.Auth;

// The API limits login attempts per address; without this header it would see every visitor as the web host.
public sealed class VisitorAddressMessageHandler : DelegatingHandler
{
    private const string ForwardedForHeader = "X-Forwarded-For";

    private readonly VisitorAddress _visitorAddress;

    public VisitorAddressMessageHandler(VisitorAddress visitorAddress)
    {
        _visitorAddress = visitorAddress;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_visitorAddress.Value is string address)
        {
            request.Headers.Remove(ForwardedForHeader);
            request.Headers.TryAddWithoutValidation(ForwardedForHeader, address);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
