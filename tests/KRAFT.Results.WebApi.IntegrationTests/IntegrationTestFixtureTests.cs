using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests;

[Collection(nameof(InfraCollection))]
public sealed class IntegrationTestFixtureTests(CollectionFixture fixture)
{
    [Fact]
    public void ReusesHost_WhenCreatingAuthorizedHttpClientAgain()
    {
        // Arrange
        using HttpClient first = fixture.CreateAuthorizedHttpClient();
        int countAfterFirst = fixture.ChildFactoryCount;

        // Act
        using HttpClient second = fixture.CreateAuthorizedHttpClient();

        // Assert
        second.ShouldNotBeSameAs(first);
        fixture.ChildFactoryCount.ShouldBe(countAfterFirst);
    }

    [Fact]
    public void ReusesHost_WhenCreatingNoNameClaimHttpClientAgain()
    {
        // Arrange
        using HttpClient first = fixture.CreateNoNameClaimHttpClient();
        int countAfterFirst = fixture.ChildFactoryCount;

        // Act
        using HttpClient second = fixture.CreateNoNameClaimHttpClient();

        // Assert
        second.ShouldNotBeSameAs(first);
        fixture.ChildFactoryCount.ShouldBe(countAfterFirst);
    }

    [Fact]
    public void ReusesHost_WhenCreatingNonAdminAuthorizedHttpClientAgain()
    {
        // Arrange
        using HttpClient first = fixture.CreateNonAdminAuthorizedHttpClient();
        int countAfterFirst = fixture.ChildFactoryCount;

        // Act
        using HttpClient second = fixture.CreateNonAdminAuthorizedHttpClient();

        // Assert
        second.ShouldNotBeSameAs(first);
        fixture.ChildFactoryCount.ShouldBe(countAfterFirst);
    }

    [Fact]
    public void ReusesHost_WhenCreatingAuthorizedHttpClientWithRecordComputationAgain()
    {
        // Arrange
        using HttpClient first = fixture.CreateAuthorizedHttpClientWithRecordComputation().Client;
        int countAfterFirst = fixture.ChildFactoryCount;

        // Act
        using HttpClient second = fixture.CreateAuthorizedHttpClientWithRecordComputation().Client;

        // Assert
        second.ShouldNotBeSameAs(first);
        fixture.ChildFactoryCount.ShouldBe(countAfterFirst);
    }

    [Fact]
    public void ReturnsSameHost_WhenCreatingAuthorizedFactoryWithRecordComputationAgain()
    {
        // Arrange
        WebApplicationFactory<Program> first = fixture.CreateAuthorizedFactoryWithRecordComputation();

        // Act
        WebApplicationFactory<Program> second = fixture.CreateAuthorizedFactoryWithRecordComputation();

        // Assert
        second.ShouldBeSameAs(first);
    }

    [Fact]
    public void DoesNotSendHeaderOfOneClient_WhenCreatingNextClient()
    {
        // Arrange
        const string headerName = "X-Set-On-One-Client";
        using HttpClient first = fixture.CreateAuthorizedHttpClient();
        first.DefaultRequestHeaders.Add(headerName, "value");

        // Act
        using HttpClient second = fixture.CreateAuthorizedHttpClient();

        // Assert
        second.DefaultRequestHeaders.Contains(headerName).ShouldBeFalse();
    }

    [Theory]
    [InlineData(nameof(CollectionFixture.CreateOwnHostClientWithProductionLoginLimits))]
    [InlineData(nameof(CollectionFixture.CreateOwnHostClientWithProductionRegisterLimit))]
    [InlineData(nameof(CollectionFixture.CreateOwnHostClientWithUnreachableDatabase))]
    public void AddsOneHostPerCall_WhenCreatingOwnHostClient(string methodName)
    {
        // Arrange
        Func<HttpClient> createClient = typeof(CollectionFixture)
            .GetMethod(methodName)!
            .CreateDelegate<Func<HttpClient>>(fixture);
        int initialCount = fixture.ChildFactoryCount;

        // Act
        using HttpClient first = createClient();
        using HttpClient second = createClient();

        // Assert
        fixture.ChildFactoryCount.ShouldBe(initialCount + 2);
    }

    [Fact]
    public void WhenCreatingChildFactory_ConfigurationFilesDoNotReloadOnChange()
    {
        // Arrange
        using WebApplicationFactory<Program> childFactory = fixture.Factory!.WithWebHostBuilder(_ => { });

        // Act
        IConfigurationBuilder configuration = childFactory.Services
            .GetRequiredService<IConfiguration>()
            .ShouldBeAssignableTo<IConfigurationBuilder>()
            .ShouldNotBeNull();

        // Assert
        configuration.Sources
            .OfType<FileConfigurationSource>()
            .ShouldNotContain(source => source.ReloadOnChange);
    }

    [Fact]
    public void SqlCommandsAreLoggedOnlyFromWarning()
    {
        // Arrange
        ILoggerFactory loggerFactory = fixture.Factory!.Services.GetRequiredService<ILoggerFactory>();

        // Act
        ILogger logger = loggerFactory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

        // Assert
        logger.ShouldSatisfyAllConditions(
            l => l.IsEnabled(LogLevel.Information).ShouldBeFalse(),
            l => l.IsEnabled(LogLevel.Warning).ShouldBeTrue());
    }
}
