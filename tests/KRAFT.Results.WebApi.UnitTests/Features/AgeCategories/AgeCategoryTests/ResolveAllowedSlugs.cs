using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.AgeCategories;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.AgeCategories.AgeCategoryTests;

public sealed class ResolveAllowedSlugs
{
    private static readonly DateOnly MeetDate = new(2026, 6, 1);

    [Fact]
    public void KeepsEveryEligibleCategory_MostSpecificFirst_WhenMeetIsForAllGroups()
    {
        // Act
        IReadOnlyList<string> result = AgeCategory.ResolveAllowedSlugs(
            new DateOnly(2009, 1, 1), MeetDate, MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters);

        // Assert
        result.ShouldBe(["subjunior", "junior", "open"]);
    }

    [Fact]
    public void GivesOpenOnly_ForASubjunior_AtAnOpenOnlyMeet()
    {
        // Act
        IReadOnlyList<string> result = AgeCategory.ResolveAllowedSlugs(new DateOnly(2009, 1, 1), MeetDate, MeetAgeGroups.Open);

        // Assert
        result.ShouldBe(["open"]);
    }

    [Fact]
    public void GivesJuniorCategories_ForASubjunior_AtAJuniorsOnlyMeet()
    {
        // Act
        IReadOnlyList<string> result = AgeCategory.ResolveAllowedSlugs(new DateOnly(2009, 1, 1), MeetDate, MeetAgeGroups.Juniors);

        // Assert
        result.ShouldBe(["subjunior", "junior"]);
    }

    [Fact]
    public void GivesNothing_ForAnOpenLifter_AtAMastersOnlyMeet()
    {
        // Act
        IReadOnlyList<string> result = AgeCategory.ResolveAllowedSlugs(new DateOnly(1996, 1, 1), MeetDate, MeetAgeGroups.Masters);

        // Assert
        result.ShouldBeEmpty();
    }

    [Fact]
    public void GivesMastersCategory_ForAMastersLifter_AtAMastersOnlyMeet()
    {
        // Act
        IReadOnlyList<string> result = AgeCategory.ResolveAllowedSlugs(new DateOnly(1979, 1, 1), MeetDate, MeetAgeGroups.Masters);

        // Assert
        result.ShouldBe(["masters1"]);
    }

    [Fact]
    public void CountsAMissingDateOfBirthAsOpen()
    {
        // Act
        IReadOnlyList<string> result = AgeCategory.ResolveAllowedSlugs(null, MeetDate, MeetAgeGroups.Open | MeetAgeGroups.Masters);

        // Assert
        result.ShouldBe(["open"]);
    }

    [Fact]
    public void GivesNothing_ForAMissingDateOfBirth_AtAMeetWithoutOpen()
    {
        // Act
        IReadOnlyList<string> result = AgeCategory.ResolveAllowedSlugs(null, MeetDate, MeetAgeGroups.Masters);

        // Assert
        result.ShouldBeEmpty();
    }
}
