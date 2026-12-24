using KRAFT.Results.Contracts.Meets;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Contracts;

public sealed class MeetAgeGroupsTests
{
    private const MeetAgeGroups AllGroups = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters;

    [Theory]
    [InlineData(MeetAgeGroups.Juniors, "Unglingar")]
    [InlineData(MeetAgeGroups.Open, "Opinn flokkur")]
    [InlineData(MeetAgeGroups.Masters, "Öldungar")]
    public void Labels_WhenLimitedToOneGroup_NamesThatGroup(MeetAgeGroups groups, string expected)
    {
        // Act
        IReadOnlyList<string> labels = groups.Labels();

        // Assert
        labels.ShouldBe([expected]);
    }

    [Fact]
    public void Labels_WhenLimitedToTwoGroups_NamesBothInGroupOrder()
    {
        // Act
        IReadOnlyList<string> labels = (MeetAgeGroups.Masters | MeetAgeGroups.Juniors).Labels();

        // Assert
        labels.ShouldBe(["Unglingar", "Öldungar"]);
    }

    [Theory]
    [InlineData(MeetAgeGroups.None)]
    [InlineData(AllGroups)]
    public void Labels_WhenOpenToEveryone_IsEmpty(MeetAgeGroups groups)
    {
        // Act
        IReadOnlyList<string> labels = groups.Labels();

        // Assert
        labels.ShouldBeEmpty();
    }

    [Fact]
    public void AgeCategorySlugs_ForJuniors_AreSubjuniorAndJunior()
    {
        // Act
        IReadOnlyList<string> slugs = MeetAgeGroups.Juniors.AgeCategorySlugs();

        // Assert
        slugs.ShouldBe(["subjunior", "junior"]);
    }

    [Fact]
    public void AgeCategorySlugs_ForOpen_IsOpen()
    {
        // Act
        IReadOnlyList<string> slugs = MeetAgeGroups.Open.AgeCategorySlugs();

        // Assert
        slugs.ShouldBe(["open"]);
    }

    [Fact]
    public void AgeCategorySlugs_ForMasters_AreTheFourMastersCategories()
    {
        // Act
        IReadOnlyList<string> slugs = MeetAgeGroups.Masters.AgeCategorySlugs();

        // Assert
        slugs.ShouldBe(["masters1", "masters2", "masters3", "masters4"]);
    }

    [Fact]
    public void AgeCategorySlugs_ForTwoGroups_AreBothGroupsCategories()
    {
        // Act
        IReadOnlyList<string> slugs = (MeetAgeGroups.Juniors | MeetAgeGroups.Open).AgeCategorySlugs();

        // Assert
        slugs.ShouldBe(["subjunior", "junior", "open"]);
    }

    [Theory]
    [InlineData(MeetAgeGroups.None)]
    [InlineData(AllGroups)]
    public void AgeCategorySlugs_WhenOpenToEveryone_AreAllSevenCategories(MeetAgeGroups groups)
    {
        // Act
        IReadOnlyList<string> slugs = groups.AgeCategorySlugs();

        // Assert
        slugs.ShouldBe(["subjunior", "junior", "open", "masters1", "masters2", "masters3", "masters4"]);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Juniors, "Mótið er aðeins fyrir unglinga.")]
    [InlineData(MeetAgeGroups.Juniors | MeetAgeGroups.Masters, "Mótið er aðeins fyrir unglinga og öldunga.")]
    [InlineData(MeetAgeGroups.Open, "Mótið er aðeins fyrir opinn flokk.")]
    public void OnlyForSentence_NamesGroupsInOrderJoinedByOg(MeetAgeGroups groups, string expected)
    {
        // Act
        string sentence = groups.OnlyForSentence();

        // Assert
        sentence.ShouldBe(expected);
    }
}
