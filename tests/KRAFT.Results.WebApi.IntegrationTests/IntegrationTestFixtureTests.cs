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
    public void TracksChildFactory_WhenCreatingAuthorizedHttpClient()
    {
        // Arrange
        int initialCount = fixture.ChildFactoryCount;

        // Act
        fixture.CreateAuthorizedHttpClient();

        // Assert
        fixture.ChildFactoryCount.ShouldBeGreaterThan(initialCount);
    }

    [Fact]
    public void TracksChildFactory_WhenCreatingNoNameClaimHttpClient()
    {
        // Arrange
        int initialCount = fixture.ChildFactoryCount;

        // Act
        fixture.CreateNoNameClaimHttpClient();

        // Assert
        fixture.ChildFactoryCount.ShouldBeGreaterThan(initialCount);
    }

    [Fact]
    public void TracksChildFactory_WhenCreatingNonAdminAuthorizedHttpClient()
    {
        // Arrange
        int initialCount = fixture.ChildFactoryCount;

        // Act
        fixture.CreateNonAdminAuthorizedHttpClient();

        // Assert
        fixture.ChildFactoryCount.ShouldBeGreaterThan(initialCount);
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
