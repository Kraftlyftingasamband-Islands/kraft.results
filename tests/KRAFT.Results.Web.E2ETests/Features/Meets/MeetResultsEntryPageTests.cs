using System.Text.RegularExpressions;

using KRAFT.Results.Tests.Shared;

using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace KRAFT.Results.Web.E2ETests.Features.Meets;

public class MeetResultsEntryPageTests(PlaywrightFixture fixture)
{
    private const string AthleteName = $"{TestSeedConstants.Athlete.FirstName} {TestSeedConstants.Athlete.LastName}";

    private readonly PlaywrightFixture _fixture = fixture;

    [Fact]
    public async Task SavesTypedAttemptAsFailed_WhenMinusIsPressedAfterTheNumberAndTheFieldIsLeftWithEnter()
    {
        // Arrange
        (IBrowserContext context, IPage page) = await _fixture.NewPageAsync();
        await using IAsyncDisposable contextGuard = context;
        await _fixture.LoginAsync(page);
        await page.GotoAsync($"{_fixture.BaseUrl}/meets/{TestDataSeeder.SeededMeetSlug}/results");
        ILocator field = page.GetByLabel($"{AthleteName}, Réttstöðulyfta, 2. tilraun");
        await Expect(field).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = PageConstants.DefaultTimeoutMs });

        try
        {
            // Act
            await field.ClickAsync();
            await field.PressSequentiallyAsync("272.5");
            await field.PressAsync("-");
            await field.PressAsync("Enter");

            // Assert
            await Expect(field).ToHaveValueAsync("272,5", new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
            await Expect(field).ToHaveClassAsync(new Regex("is-failed"));
            await page.ReloadAsync();
            await Expect(field).ToHaveValueAsync("272,5", new LocatorAssertionsToHaveValueOptions { Timeout = PageConstants.DefaultTimeoutMs });
            await Expect(field).ToHaveAttributeAsync("data-good", "false");
        }
        finally
        {
            await field.FillAsync(string.Empty);
            await field.BlurAsync();
            await Expect(field).ToHaveClassAsync(new Regex("is-empty"), new LocatorAssertionsToHaveClassOptions { Timeout = PageConstants.DefaultTimeoutMs });
        }
    }
}
