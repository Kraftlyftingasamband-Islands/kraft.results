using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs.Components.Members;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs.Members;

public sealed class ClubMemberRowTests : IDisposable
{
    private const string ImageBaseUrl = "https://example.com/images";

    private readonly BunitContext _context = new();

    public ClubMemberRowTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = ImageBaseUrl })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [Fact]
    public void ShowsNameLinkBirthYearLastYearCompetedAndMeetCount()
    {
        // Act
        IRenderedComponent<ClubMemberRow> cut = Render(
            new ClubMember("jon-jonsson", "Jón Jónsson", 1990, 5, null, 2024, false));

        // Assert
        IElement link = cut.Find("a.member-name");
        link.TextContent.ShouldBe("Jón Jónsson");
        link.GetAttribute("href").ShouldBe("/athletes/jon-jonsson");
        cut.Find(".member-born").TextContent.ShouldBe("f. 1990");
        cut.Find(".member-last-year").TextContent.ShouldBe("2024");
        cut.Find(".member-meets").TextContent.ShouldBe("5 mót");
    }

    [Fact]
    public void OmitsBirthYear_WhenUnknown()
    {
        // Act
        IRenderedComponent<ClubMemberRow> cut = Render(
            new ClubMember("jon-jonsson", "Jón Jónsson", null, 5, null, 2024, false));

        // Assert
        cut.FindAll(".member-born").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsDash_WhenMemberNeverCompeted()
    {
        // Act
        IRenderedComponent<ClubMemberRow> cut = Render(
            new ClubMember("jon-jonsson", "Jón Jónsson", 1990, 2, null, null, false));

        // Assert
        cut.Find(".member-last-year").TextContent.ShouldBe("–");
        cut.Find(".member-meets").TextContent.ShouldBe("2 mót");
    }

    [Fact]
    public void ShowsProfilePhoto_WhenMemberHasOne()
    {
        // Act
        IRenderedComponent<ClubMemberRow> cut = Render(
            new ClubMember("jon-jonsson", "Jón Jónsson", 1990, 5, "jon.jpg", 2024, false));

        // Assert
        cut.Find(".athlete-photo img").GetAttribute("src").ShouldStartWith($"{ImageBaseUrl}/jon.jpg");
    }

    [Fact]
    public void ShowsPhotoPlaceholder_WhenMemberHasNoPhoto()
    {
        // Act
        IRenderedComponent<ClubMemberRow> cut = Render(
            new ClubMember("jon-jonsson", "Jón Jónsson", 1990, 5, null, 2024, false));

        // Assert
        cut.Find(".athlete-photo svg").ShouldNotBeNull();
        cut.FindAll(".athlete-photo img").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<ClubMemberRow> Render(ClubMember member) =>
        _context.Render<ClubMemberRow>(parameters => parameters.Add(p => p.Member, member));
}
