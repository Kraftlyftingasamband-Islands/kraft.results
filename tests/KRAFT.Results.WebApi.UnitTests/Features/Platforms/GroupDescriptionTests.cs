using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Platforms.Schedule;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class GroupDescriptionTests
{
    private static readonly MeetRegisteredLifter[] Meet =
    [
        Lifter("Konur", "open", "57", 57),
        Lifter("Konur", "open", "63", 63),
        Lifter("Karlar", "open", "66", 66),
        Lifter("Karlar", "open", "74", 74),
        Lifter("Karlar", "open", "83", 83),
        Lifter("Karlar", "junior", "93", 93),
        Lifter("Karlar", "junior", "105", 105),
        Lifter("Karlar", "junior", "120", 120),
        Lifter("Karlar", "open", "120+", 999),
    ];

    [Fact]
    public void NamesEveryWomanAndConsecutiveMensClasses()
    {
        // Act
        string description = GroupDescription.For(Meet[..4], Meet);

        // Assert
        description.ShouldBe("Allar konur og karlar 66–74 kg");
    }

    [Fact]
    public void ListsClasses_WhenTheyDoNotFollowEachOther()
    {
        // Act
        string description = GroupDescription.For([Meet[4], Meet[5], Meet[8]], Meet);

        // Assert
        description.ShouldBe("Karlar 83, 93 og 120+ kg");
    }

    [Fact]
    public void NamesOneClass_WithTheSharedAgeCategory()
    {
        // Act
        string description = GroupDescription.For([Meet[6]], Meet);

        // Assert
        description.ShouldBe("Unglingaflokkur karla 105 kg");
    }

    [Fact]
    public void NamesARange_WhenClassesFollowEachOtherAmongTheMeetsClasses()
    {
        // Act
        string description = GroupDescription.For([Meet[4], Meet[5], Meet[6], Meet[7], Meet[8]], Meet);

        // Assert
        description.ShouldBe("Karlar 83–120+ kg");
    }

    [Fact]
    public void NamesAllMen_WhenTheGroupHoldsEveryMan()
    {
        // Act
        string description = GroupDescription.For(Meet[2..], Meet);

        // Assert
        description.ShouldBe("Allir karlar");
    }

    private static MeetRegisteredLifter Lifter(string gender, string ageCategorySlug, string weightCategory, decimal maxWeight) =>
        new(
            $"{gender} {weightCategory}",
            $"{gender}-{weightCategory}",
            gender,
            2000,
            ageCategorySlug == "junior" ? "Unglingaflokkur" : "Opinn flokkur",
            ageCategorySlug,
            weightCategory,
            maxWeight,
            string.Empty,
            null,
            new ParticipationCountry("ISL", "IS", "Ísland"),
            null);
}
