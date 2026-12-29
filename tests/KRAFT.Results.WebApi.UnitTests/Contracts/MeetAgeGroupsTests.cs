using KRAFT.Results.Contracts.Meets;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Contracts;

public sealed class MeetAgeGroupsTests
{
    private const MeetAgeGroups AllGroups = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters;

    [Theory]
    [InlineData(MeetAgeGroups.Juniors, "Unglingar")]
    [InlineData(MeetAgeGroups.Masters, "Öldungar")]
    public void Labels_WhenLimitedToOneGroup_NamesThatGroup(MeetAgeGroups groups, string expected)
    {
        // Act
        IReadOnlyList<string> labels = groups.Labels();

        // Assert
        labels.ShouldBe([expected]);
    }

    [Fact]
    public void Each_GivesEachGroupInGroupOrder()
    {
        // Act
        IReadOnlyList<MeetAgeGroups> each = (MeetAgeGroups.Masters | MeetAgeGroups.Juniors | MeetAgeGroups.Open).Each();

        // Assert
        each.ShouldBe([MeetAgeGroups.Juniors, MeetAgeGroups.Open, MeetAgeGroups.Masters]);
    }

    [Fact]
    public void Each_GivesNothingForNone()
    {
        // Act
        IReadOnlyList<MeetAgeGroups> each = MeetAgeGroups.None.Each();

        // Assert
        each.ShouldBeEmpty();
    }

    [Fact]
    public void Labels_WhenLimitedToTwoGroups_NamesBothInGroupOrder()
    {
        // Act
        IReadOnlyList<string> labels = (MeetAgeGroups.Masters | MeetAgeGroups.Juniors).Labels();

        // Assert
        labels.ShouldBe(["Unglingar", "Öldungar"]);
    }

    [Fact]
    public void Labels_WhenOpenWithAnotherGroup_NamesOpenBetweenTheOthersInGroupOrder()
    {
        // Act
        IReadOnlyList<string> labels = (MeetAgeGroups.Masters | MeetAgeGroups.Open).Labels();

        // Assert
        labels.ShouldBe(["Opinn flokkur", "Öldungar"]);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Open)]
    [InlineData(AllGroups)]
    [InlineData(MeetAgeGroups.None)]
    public void Labels_WhenOpenOnlyOrEveryoneOrNoneStored_IsEmpty(MeetAgeGroups groups)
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
    public void AgeCategorySlugs_ForEveryGroupOrNoneStored_AreAllSevenCategories(MeetAgeGroups groups)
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

    [Theory]
    [InlineData(MeetAgeGroups.Juniors)]
    [InlineData(MeetAgeGroups.Open)]
    [InlineData(MeetAgeGroups.Masters)]
    [InlineData(AllGroups)]
    public void IsValid_WithAtLeastOneGroup_IsTrue(MeetAgeGroups groups)
    {
        // Act
        bool valid = groups.IsValid();

        // Assert
        valid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(MeetAgeGroups.None)]
    [InlineData((MeetAgeGroups)8)]
    [InlineData(MeetAgeGroups.Open | (MeetAgeGroups)16)]
    public void IsValid_WithNoGroupOrUndefinedBits_IsFalse(MeetAgeGroups groups)
    {
        // Act
        bool valid = groups.IsValid();

        // Assert
        valid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Íslandsmeistaramót unglinga", MeetAgeGroups.Juniors)]
    [InlineData("Evrópumeistaramót unglinga, opnum flokki og öldunga", AllGroups)]
    [InlineData("Íslandsmeistaramót ungmenna", MeetAgeGroups.Juniors)]
    [InlineData("Drengjamót", MeetAgeGroups.Juniors)]
    [InlineData("Stúlknamót", MeetAgeGroups.Juniors)]
    [InlineData("World Classic Junior Championships", MeetAgeGroups.Juniors)]
    [InlineData("Nordisk mesterskap ungdom", MeetAgeGroups.Juniors)]
    [InlineData("European Youth Cup", MeetAgeGroups.Juniors)]
    [InlineData("Western Europe Cup Jr", MeetAgeGroups.Juniors)]
    [InlineData("Jr. Nationals", MeetAgeGroups.Juniors)]
    [InlineData("Íslandsmeistaramót öldunga", MeetAgeGroups.Masters)]
    [InlineData("World Masters Championships", MeetAgeGroups.Masters)]
    [InlineData("Mót í opnum flokki", MeetAgeGroups.Open)]
    [InlineData("Mót fyrir opinn flokk", MeetAgeGroups.Open)]
    [InlineData("European Open Championships", MeetAgeGroups.Open)]
    [InlineData("ÍSLANDSMEISTARAMÓT UNGLINGA", MeetAgeGroups.Juniors)]
    [InlineData("World Open, Junior and Masters Championships", AllGroups)]
    public void FromTitle_NamesTheGroupsTheTitleMentions(string title, MeetAgeGroups expected)
    {
        // Act
        MeetAgeGroups groups = MeetAgeGroupsExtensions.FromTitle(title);

        // Assert
        groups.ShouldBe(expected);
    }

    [Theory]
    [InlineData("Íslandsmeistaramót")]
    [InlineData("Bikarmót í klassískum kraftlyftingum")]
    [InlineData("Reopening meet")]
    [InlineData("Openhouse cup")]
    [InlineData("Jrmót")]
    [InlineData("")]
    public void FromTitle_WhenTitleNamesNoGroup_IsNone(string title)
    {
        // Act
        MeetAgeGroups groups = MeetAgeGroupsExtensions.FromTitle(title);

        // Assert
        groups.ShouldBe(MeetAgeGroups.None);
    }
}
