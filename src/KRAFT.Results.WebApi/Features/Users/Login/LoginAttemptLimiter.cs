using System.Net;
using System.Threading.RateLimiting;

namespace KRAFT.Results.WebApi.Features.Users.Login;

// Partitioned by address and account together, so a stranger cannot lock someone out and
// people sharing one address do not block each other.
internal sealed class LoginAttemptLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter;

    public LoginAttemptLimiter(int permitLimit, TimeSpan window)
    {
        _limiter = PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
            }));
    }

    public bool TryAcquire(IPAddress? address, string? account)
    {
        string key = $"{address?.ToString() ?? "anonymous"}\n{account?.Trim().ToUpperInvariant()}";
        using RateLimitLease lease = _limiter.AttemptAcquire(key);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
