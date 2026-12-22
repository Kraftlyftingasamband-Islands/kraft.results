using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Web.Client.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class CountryFlagTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void RendersFlagImageNamedByLowerCaseAlpha2Code_WithEmptyAlt()
    {
        // Arrange
        ParticipationCountry norway = new("NOR", "NO", "Noregur");

        // Act
        IRenderedComponent<CountryFlag> cut = Render(norway);

        // Assert
        IElement image = cut.Find(".country-flag img");
        image.GetAttribute("src").ShouldBe("/images/flags/no.svg");
        image.GetAttribute("alt").ShouldBe(string.Empty);
    }

    [Fact]
    public void ShowsAlpha3Code_HiddenFromScreenReaders()
    {
        // Arrange
        ParticipationCountry norway = new("NOR", "NO", "Noregur");

        // Act
        IRenderedComponent<CountryFlag> cut = Render(norway);

        // Assert
        IElement code = cut.Find(".country-flag .country-flag-code");
        code.TextContent.ShouldBe("NOR");
        code.GetAttribute("aria-hidden").ShouldBe("true");
    }

    [Fact]
    public void UsesIcelandicNameAsTooltipAndScreenReaderText()
    {
        // Arrange
        ParticipationCountry norway = new("NOR", "NO", "Noregur");

        // Act
        IRenderedComponent<CountryFlag> cut = Render(norway);

        // Assert
        cut.Find(".country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".country-flag .visually-hidden").TextContent.ShouldBe("Noregur");
    }

    [Theory]
    [InlineData("ANT", "AN")]
    [InlineData("XEA", "EA")]
    [InlineData("001", "001")]
    public void ShowsCodeWithoutImage_WhenNoFlagFileExists(string code, string alpha2Code)
    {
        // Arrange
        ParticipationCountry country = new(code, alpha2Code, "Land án fána");

        // Act
        IRenderedComponent<CountryFlag> cut = Render(country);

        // Assert
        cut.FindAll(".country-flag img").Count.ShouldBe(0);
        cut.Find(".country-flag .country-flag-code").TextContent.ShouldBe(code);
    }

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<CountryFlag> Render(ParticipationCountry country) =>
        _context.Render<CountryFlag>(parameters => parameters.Add(p => p.Country, country));
}
