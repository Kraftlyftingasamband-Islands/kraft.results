using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

internal static class RegistrationRace
{
    // Sends the request while another transaction holds the row of the meet's only registration, and commits the change
    // to it once the request waits for that row.
    internal static async Task<HttpResponseMessage> SendWhileRegistrationChangesAsync(
        CollectionFixture fixture,
        HttpClient admin,
        string meet,
        Func<Task<HttpResponseMessage>> send,
        Action<Nomination, User> change)
    {
        int meetId = await NominationTestApi.MeetIdAsync(admin, meet);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        User user = await dbContext.Set<User>().FirstAsync(CancellationToken.None);
        await using IDbContextTransaction other = await dbContext.Database.BeginTransactionAsync(CancellationToken.None);
        Nomination registration = await dbContext.Set<Nomination>()
            .FromSql($"SELECT * FROM dbo.Nominations WITH (UPDLOCK) WHERE MeetId = {meetId}")
            .SingleAsync(CancellationToken.None);

        Task<HttpResponseMessage> sending = send();
        await WaitUntilBlockingAsync(dbContext);
        change(registration, user);
        await dbContext.SaveChangesAsync(CancellationToken.None);
        await other.CommitAsync(CancellationToken.None);
        return await sending;
    }

    // Sends the request while another transaction holds the row of the meet's only participation, then has that
    // transaction ask for the registration the request holds. Of the two, the database ends the request's transaction.
    internal static async Task<HttpResponseMessage> SendIntoDeadlockAsync(
        CollectionFixture fixture,
        HttpClient admin,
        string meet,
        Func<Task<HttpResponseMessage>> send)
    {
        int meetId = await NominationTestApi.MeetIdAsync(admin, meet);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction other = await dbContext.Database.BeginTransactionAsync(CancellationToken.None);
            await dbContext.Database.ExecuteSqlRawAsync("SET DEADLOCK_PRIORITY HIGH", CancellationToken.None);
            await dbContext.Set<Participation>()
                .FromSql($"SELECT * FROM dbo.Participations WITH (UPDLOCK) WHERE MeetId = {meetId}")
                .AsNoTracking()
                .SingleAsync(CancellationToken.None);

            Task<HttpResponseMessage> sending = send();
            await WaitUntilBlockingAsync(dbContext);
            await dbContext.Set<Nomination>()
                .FromSql($"SELECT * FROM dbo.Nominations WITH (UPDLOCK) WHERE MeetId = {meetId}")
                .AsNoTracking()
                .SingleAsync(CancellationToken.None);
            await other.CommitAsync(CancellationToken.None);
            return await sending;
        });
    }

    // Returns once another request waits for a lock the given context's transaction holds.
    internal static async Task WaitUntilBlockingAsync(ResultsDbContext dbContext)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));

        while (await dbContext.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.dm_exec_requests WHERE blocking_session_id = @@SPID").SingleAsync(timeout.Token) == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }
}
