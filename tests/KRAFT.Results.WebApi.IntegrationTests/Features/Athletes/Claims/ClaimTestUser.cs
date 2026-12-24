using KRAFT.Results.Contracts.Users;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

internal sealed record class ClaimTestUser(int UserId, CreateUserCommand Command, HttpClient Client);
