using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class GroupProposalTests
{
    private const int Max = GroupProposal.MaxGroupSize;

    private int _nextAthleteId = 1;

    [Fact]
    public void ProposesOneGroup_When12LiftersAndOneGenderHasFewerThanSix()
    {
        // Arrange
        List<ProposalLifter> lifters = [.. Lifters(Gender.Female, 63, 3), .. Lifters(Gender.Male, 83, 5), .. Lifters(Gender.Male, 93, 4)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose(lifters, Max);

        // Assert
        groups.Select(g => g.Count).ShouldBe([12]);
    }

    [Fact]
    public void SplitsGenders_When12LiftersAndBothGendersHaveSix()
    {
        // Arrange
        List<ProposalLifter> women = [.. Lifters(Gender.Female, 63, 6)];
        List<ProposalLifter> men = [.. Lifters(Gender.Male, 83, 6)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose([.. men, .. women], Max);

        // Assert
        groups.Count.ShouldBe(2);
        groups[0].ShouldBe(women.Select(l => l.AthleteId), ignoreOrder: true);
        groups[1].ShouldBe(men.Select(l => l.AthleteId), ignoreOrder: true);
    }

    [Fact]
    public void ProposesOneGroup_When14LiftersOfOneGender()
    {
        // Arrange
        List<ProposalLifter> lifters = [.. Lifters(Gender.Male, 74, 4), .. Lifters(Gender.Male, 83, 5), .. Lifters(Gender.Male, 93, 5)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose(lifters, Max);

        // Assert
        groups.Select(g => g.Count).ShouldBe([14]);
    }

    [Fact]
    public void ProposesEqualGroupsInClassOrder_When26LiftersOfOneGender()
    {
        // Arrange
        List<ProposalLifter> light = [.. Lifters(Gender.Male, 66, 3), .. Lifters(Gender.Male, 74, 4), .. Lifters(Gender.Male, 83, 6)];
        List<ProposalLifter> heavy = [.. Lifters(Gender.Male, 93, 6), .. Lifters(Gender.Male, 105, 4), .. Lifters(Gender.Male, 120, 3)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose([.. heavy, .. light], Max);

        // Assert
        groups.Count.ShouldBe(2);
        groups[0].ShouldBe(light.Select(l => l.AthleteId), ignoreOrder: true);
        groups[1].ShouldBe(heavy.Select(l => l.AthleteId), ignoreOrder: true);
    }

    [Fact]
    public void ProposesThreeGroups_When7WomenAnd19Men()
    {
        // Arrange
        List<ProposalLifter> women = [.. Lifters(Gender.Female, 57, 2), .. Lifters(Gender.Female, 63, 2), .. Lifters(Gender.Female, 69, 3)];
        List<ProposalLifter> men = [.. Lifters(Gender.Male, 66, 3), .. Lifters(Gender.Male, 74, 3), .. Lifters(Gender.Male, 83, 4), .. Lifters(Gender.Male, 93, 4), .. Lifters(Gender.Male, 105, 3), .. Lifters(Gender.Male, 120, 2)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose([.. women, .. men], Max);

        // Assert
        groups.Select(g => g.Count).ShouldBe([7, 10, 9]);
        groups[0].ShouldBe(women.Select(l => l.AthleteId), ignoreOrder: true);
    }

    [Fact]
    public void ProposesTwoFullGroups_When28LiftersFitWholeClasses()
    {
        // Arrange
        List<ProposalLifter> lifters = [.. Lifters(Gender.Male, 74, 7), .. Lifters(Gender.Male, 83, 7), .. Lifters(Gender.Male, 93, 7), .. Lifters(Gender.Male, 105, 7)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose(lifters, Max);

        // Assert
        groups.Select(g => g.Count).ShouldBe([14, 14]);
    }

    [Fact]
    public void ProposesOneGroupMore_When28LiftersDoNotFitWholeClassesInTwo()
    {
        // Arrange
        List<ProposalLifter> lifters = [.. Lifters(Gender.Male, 74, 10), .. Lifters(Gender.Male, 83, 8), .. Lifters(Gender.Male, 93, 10)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose(lifters, Max);

        // Assert
        groups.Select(g => g.Count).ShouldBe([10, 8, 10]);
    }

    [Fact]
    public void ProposesFourGroupsWithTheSmallestSpread_When45Lifters()
    {
        // Arrange
        int[] classSizes = [3, 4, 5, 6, 4, 3, 5, 4, 6, 5];
        List<ProposalLifter> lifters = [.. classSizes.SelectMany((size, i) => Lifters(Gender.Male, 50 + (i * 10), size))];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose(lifters, Max);

        // Assert
        groups.Count.ShouldBe(4);
        groups.Sum(g => g.Count).ShouldBe(45);
        (groups.Max(g => g.Count) - groups.Min(g => g.Count)).ShouldBe(1);
    }

    [Fact]
    public void KeepsClassOrder_WhenItCostsNoSpread()
    {
        // Arrange
        int[] classSizes = [3, 4, 5, 2, 6, 4];
        List<List<ProposalLifter>> classes = [.. classSizes.Select((size, i) => Lifters(Gender.Male, 50 + (i * 10), size).ToList())];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose([.. classes.SelectMany(c => c)], Max);

        // Assert
        List<int> groupOfClass = [.. classes.Select(c => groups.Select((g, i) => (g, i)).Single(x => x.g.Contains(c[0].AthleteId)).i)];
        groupOfClass.ShouldBe(groupOfClass.Order().ToList());
    }

    [Fact]
    public void MixesGenders_WhenOneGenderHasFewerThanSix()
    {
        // Arrange
        List<ProposalLifter> women = [.. Lifters(Gender.Female, 63, 3)];
        List<ProposalLifter> men = [.. Lifters(Gender.Male, 83, 8), .. Lifters(Gender.Male, 93, 9)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose([.. men, .. women], Max);

        // Assert
        groups.Select(g => g.Count).ShouldBe([11, 9]);
        groups[0].ShouldContain(women[0].AthleteId);
    }

    [Fact]
    public void SplitsAClassLargerThanTheMaximumByCurrentResult_LiftersWithoutOneFirst()
    {
        // Arrange
        List<ProposalLifter> lifters = [.. Enumerable.Range(1, 16).Select(i => Lifter(Gender.Male, 93, $"Lyftari {i:D2}", i * 10m))];
        ProposalLifter withoutResult = Lifter(Gender.Male, 93, "Ari", null);

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose([.. lifters, withoutResult], Max);

        // Assert
        groups.Select(g => g.Count).ShouldBe([9, 8]);
        groups[0].ShouldBe([withoutResult.AthleteId, .. lifters.Take(8).Select(l => l.AthleteId)]);
    }

    [Fact]
    public void AllowsTwentyInAGroup_WithTheBenchpressMaximum()
    {
        // Arrange
        List<ProposalLifter> lifters = [.. Lifters(Gender.Male, 83, 10), .. Lifters(Gender.Male, 93, 10)];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose(lifters, GroupProposal.MaxBenchpressGroupSize);

        // Assert
        groups.Select(g => g.Count).ShouldBe([20]);
    }

    [Fact]
    public void ProposesOneGroupOfOne_WhenTheMeetHasOneLifter()
    {
        // Arrange
        ProposalLifter lifter = Lifter(Gender.Female, 57, "Alda", null);

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose([lifter], Max);

        // Assert
        groups.ShouldHaveSingleItem().ShouldBe([lifter.AthleteId]);
    }

    [Fact]
    public void GivesTheSameProposal_WhateverTheInputOrder()
    {
        // Arrange
        int[] classSizes = [3, 4, 5, 6, 4, 3, 5, 4, 6, 5];
        List<ProposalLifter> lifters = [.. classSizes.SelectMany((size, i) => Lifters(Gender.Male, 50 + (i * 10), size))];

        // Act
        IReadOnlyList<IReadOnlyList<int>> forward = GroupProposal.Propose(lifters, Max);
        IReadOnlyList<IReadOnlyList<int>> backward = GroupProposal.Propose([.. Enumerable.Reverse(lifters)], Max);

        // Assert
        backward.Select(g => g.Order().ToList()).ShouldBe(forward.Select(g => g.Order().ToList()));
    }

    [Fact]
    public void ProposesQuickly_For69LiftersInManySmallClasses()
    {
        // Arrange
        List<ProposalLifter> lifters = [.. Enumerable.Range(0, 23).SelectMany(i => Lifters(i < 8 ? Gender.Female : Gender.Male, 40 + (i * 5), 3))];

        // Act
        IReadOnlyList<IReadOnlyList<int>> groups = GroupProposal.Propose(lifters, Max);

        // Assert
        groups.Sum(g => g.Count).ShouldBe(69);
    }

    private IEnumerable<ProposalLifter> Lifters(Gender gender, int weightClass, int count) =>
        [.. Enumerable.Range(0, count).Select(i => Lifter(gender, weightClass, $"Lyftari {weightClass}-{i}", null))];

    private ProposalLifter Lifter(Gender gender, int weightClass, string name, decimal? currentResult) =>
        new(_nextAthleteId++, name, new LifterClass(gender, "open", weightClass, weightClass.ToString(System.Globalization.CultureInfo.InvariantCulture), weightClass), currentResult);
}
