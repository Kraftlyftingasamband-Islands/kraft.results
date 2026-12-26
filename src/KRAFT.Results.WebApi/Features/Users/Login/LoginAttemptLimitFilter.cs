using KRAFT.Results.Contracts.Users;

namespace KRAFT.Results.WebApi.Features.Users.Login;

// The account comes from the request body, which a rate limiter partition key cannot read.
internal sealed class LoginAttemptLimitFilter(LoginAttemptLimiter limiter) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        LoginCommand command = context.GetArgument<LoginCommand>(0);

        if (!limiter.TryAcquire(context.HttpContext.Connection.RemoteIpAddress, command.Username))
        {
            return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        return await next(context);
    }
}
