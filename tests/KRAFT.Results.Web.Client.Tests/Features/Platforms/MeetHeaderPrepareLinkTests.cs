using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Header;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

// The prepare link is in the meet bar (MeetBarTests); the header keeps only "Eyða", for an admin.
public sealed class MeetHeaderPrepareLinkTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsNoButtons_ToMeetOperatorOnUpcomingDomesticMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet(isUpcoming: true));

        // Assert
        cut.FindAll(".admin-actions").ShouldBeEmpty();
        cut.FindAll("a[href='/meets/test-meet/prepare']").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsOnlyTheDeleteButton_ToAdminOnOngoingDomesticMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet(isOngoing: true));

        // Assert
        IElement button = cut.FindAll(".admin-actions .btn-action").ShouldHaveSingleItem();
        button.GetAttribute("aria-label").ShouldBe("Eyða móti");
        button.TextContent.Trim().ShouldBe("Eyða");
    }

    [Fact]
    public void ShowsNoButtons_ToMeetOperatorOnInternationalMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet(isUpcoming: true, isInternational: true));

        // Assert
        cut.FindAll(".admin-actions").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoButtons_ToMeetOperatorOnPastMeet()
    {
        // Arrange
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");

        // Act
        IRenderedComponent<MeetHeaderCard> cut = Render(Meet());

        // Assert
        cut.FindAll(".admin-actions").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoButtons_ToVisitor()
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
