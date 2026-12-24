using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory;

public sealed class ClubHistoryStampsTests
{
    private static readonly DateOnly Joined = new(2025, 12, 1);
    private static readonly DateOnly Earlier = new(2025, 9, 1);
    private static readonly DateOnly Earliest = new(2025, 6, 1);

    private readonly Club _club = new ClubBuilder().WithId(1).Build();
    private readonly Club _otherClub = new ClubBuilder().WithId(2).Build();
    private readonly User _kraft = new UserBuilder().WithUsername("kraft").Build();
    private readonly User _clubAdmin = new UserBuilder().WithUsername("felag").Build();

    [Fact]
    public void Create_StampsCreatorAndLeavesChangedEmpty()
    {
        // Act
        ClubHistoryEntry entry = CreateAthlete(_kraft, enteredByClub: false).ClubHistory.Single();

        // Assert
        entry.CreatedBy.ShouldBe("kraft");
        entry.CreatedOn.ShouldNotBeNull().ShouldBe(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        entry.ChangedBy.ShouldBeNull();
        entry.ChangedOn.ShouldBeNull();
    }

    [Fact]
    public void Create_LeavesNoMark_WhenKraftEntersTheDate()
    {
        // Act
        ClubHistoryEntry entry = CreateAthlete(_kraft, enteredByClub: false).ClubHistory.Single();

        // Assert
        entry.EnteredByClubBy.ShouldBeNull();
        entry.EnteredByClubOn.ShouldBeNull();
        entry.EnteredByClubPreviousStartDate.ShouldBeNull();
    }

    [Fact]
    public void Create_MarksEntryWithoutEarlierDate_WhenClubEntersTheDate()
    {
        // Act
        ClubHistoryEntry entry = CreateAthlete(_clubAdmin, enteredByClub: true).ClubHistory.Single();

        // Assert
        entry.EnteredByClubBy.ShouldBe("felag");
        entry.EnteredByClubOn.ShouldNotBeNull().ShouldBe(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        entry.EnteredByClubPreviousStartDate.ShouldBeNull();
    }

    [Fact]
    public void CreateForClub_TakesDateOfBirthAndKennitalaFromTheKennitala()
    {
        // Act
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubAdmin, enteredByClub: true);

        // Assert
        athlete.DateOfBirth.ShouldBe(new DateOnly(1990, 1, 1));
        athlete.Kennitala.ShouldNotBeNull().Formatted.ShouldBe("010190-2009");
    }

    [Fact]
    public void AddClubHistoryEntry_StampsCreator()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_kraft, enteredByClub: false);

        // Act
        ClubHistoryEntry entry = athlete.AddClubHistoryEntry(_clubAdmin, _otherClub, Joined.AddYears(1), hasBoardExemption: false).FromResult();

        // Assert
        entry.CreatedBy.ShouldBe("felag");
        entry.CreatedOn.ShouldNotBeNull();
        entry.ChangedBy.ShouldBeNull();
    }

    [Fact]
    public void Correct_StampsChangerAndKeepsCreator()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_kraft, enteredByClub: false);
        ClubHistoryEntry entry = athlete.ClubHistory.Single();

        // Act
        athlete.CorrectClubHistoryEntry(_clubAdmin, entry.ClubHistoryEntryId, _club, Earlier, byClub: true);

        // Assert
        entry.CreatedBy.ShouldBe("kraft");
        entry.ChangedBy.ShouldBe("felag");
        entry.ChangedOn.ShouldNotBeNull().ShouldBe(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Correct_MarksEntryWithDateBeforeTheChange_WhenClubCorrects()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_kraft, enteredByClub: false);
        ClubHistoryEntry entry = athlete.ClubHistory.Single();

        // Act
        athlete.CorrectClubHistoryEntry(_clubAdmin, entry.ClubHistoryEntryId, _club, Earlier, byClub: true);

        // Assert
        entry.StartDate.ShouldBe(Earlier);
        entry.EnteredByClubBy.ShouldBe("felag");
        entry.EnteredByClubOn.ShouldNotBeNull();
        entry.EnteredByClubPreviousStartDate.ShouldBe(Joined);
    }

    [Fact]
    public void Correct_KeepsDateFromBeforeTheClubsFirstChange_WhenClubCorrectsAgain()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_kraft, enteredByClub: false);
        ClubHistoryEntry entry = athlete.ClubHistory.Single();
        athlete.CorrectClubHistoryEntry(_clubAdmin, entry.ClubHistoryEntryId, _club, Earlier, byClub: true);

        // Act
        athlete.CorrectClubHistoryEntry(_clubAdmin, entry.ClubHistoryEntryId, _club, Earliest, byClub: true);

        // Assert
        entry.StartDate.ShouldBe(Earliest);
        entry.EnteredByClubPreviousStartDate.ShouldBe(Joined);
    }

    [Fact]
    public void Correct_KeepsNoEarlierDate_WhenClubCorrectsTheDateItEntered()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_clubAdmin, enteredByClub: true);
        ClubHistoryEntry entry = athlete.ClubHistory.Single();

        // Act
        athlete.CorrectClubHistoryEntry(_clubAdmin, entry.ClubHistoryEntryId, _club, Earlier, byClub: true);

        // Assert
        entry.EnteredByClubBy.ShouldBe("felag");
        entry.EnteredByClubPreviousStartDate.ShouldBeNull();
    }

    [Fact]
    public void Correct_ClearsMark_WhenKraftCorrects()
    {
        // Arrange
        WebApi.Features.Athletes.Athlete athlete = CreateAthlete(_kraft, enteredByClub: false);
        ClubHistoryEntry entry = athlete.ClubHistory.Single();
        athlete.CorrectClubHistoryEntry(_clubAdmin, entry.ClubHistoryEntryId, _club, Earlier, byClub: true);

        // Act
        athlete.CorrectClubHistoryEntry(_kraft, entry.ClubHistoryEntryId, _club, Earlier, byClub: false);

        // Assert
        entry.EnteredByClubBy.ShouldBeNull();
        entry.EnteredByClubOn.ShouldBeNull();
        entry.EnteredByClubPreviousStartDate.ShouldBeNull();
        entry.ChangedBy.ShouldBe("kraft");
    }

    private WebApi.Features.Athletes.Athlete CreateAthlete(User creator, bool enteredByClub)
    {
        WebApi.Features.Athletes.Athlete athlete = enteredByClub
            ? WebApi.Features.Athletes.Athlete.CreateForClub(
                creator, Kennitala.Create("0101902009").FromResult(), "John", "Doe", "m", Country.Iceland, _club, Joined, enteredByClub: true, takenSlugs: new HashSet<string>()).FromResult()
            : WebApi.Features.Athletes.Athlete.Create(
                creator, "John", "Doe", "m", Country.Iceland, null, _club, Joined).FromResult();
        Helpers.ParticipationTestHelper.SetProperty(athlete.ClubHistory.Single(), nameof(ClubHistoryEntry.ClubHistoryEntryId), 1);
        return athlete;
    }
}
