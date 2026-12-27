using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Header;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class MeetHeaderPrepareLinkTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsOnlyThePrepareLink_ToMeetOperatorOnUpcomingDomesticMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet(isUpcoming: true));

        // Assert
        IElement link = cut.FindAll(".admin-actions .btn-action").ShouldHaveSingleItem();
        link.TextContent.ShouldBe("Undirbúa mót");
        link.GetAttribute("href").ShouldBe("/meets/test-meet/prepare");
    }

    [Fact]
    public void ShowsThePrepareLinkBesideTheAdminButtons_ToAdminOnOngoingDomesticMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet(isOngoing: true));

        // Assert
        cut.FindAll(".admin-actions .btn-action").Select(b => b.GetAttribute("aria-label"))
            .ShouldBe(["Undirbúa mót", "Skrá úrslit", "Breyta móti", "Eyða móti"]);
    }

    [Fact]
    public void HidesThePrepareLink_OnInternationalMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet(isUpcoming: true, isInternational: true));

        // Assert
        cut.FindAll(".admin-actions .btn-action").ShouldBeEmpty();
    }

    [Fact]
    public void HidesThePrepareLink_OnPastMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet());

        // Assert
        cut.FindAll(".admin-actions .btn-action").ShouldBeEmpty();
    }

    [Fact]
    public void HidesThePrepareLink_FromVisitor()
    {
        // Arrange
        _context.AddAuthorization();

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet(isUpcoming: true));

        // Assert
        cut.FindAll(".admin-actions").ShouldBeEmpty();
    }

    public void Dispose() => _context.Dispose();

    private static MeetDetails Meet(bool isUpcoming = false, bool isOngoing = false, bool isInternational = false) =>
        new(
            1,
            "Íslandsmót",
            "test-meet",
            "Reykjavík",
            string.Empty,
            new DateOnly(2027, 3, 13),
            null,
            "Kraftlyftingar",
            1,
            string.Empty,
            true,
            true,
            true,
            true,
            true,
            true,
            true,
            true,
            [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
            0,
            isUpcoming,
            isInternational,
            null,
            false,
            MeetAgeGroups.None,
            false,
            false,
            isOngoing);

    private IRenderedComponent<MeetHeaderCard> Render(MeetDetails meet) =>
        _context.Render<MeetHeaderCard>(parameters => parameters
            .Add(p => p.Meet, meet)
            .Add(p => p.ParticipantCount, 0)
            .Add(p => p.Winners, []));
}
