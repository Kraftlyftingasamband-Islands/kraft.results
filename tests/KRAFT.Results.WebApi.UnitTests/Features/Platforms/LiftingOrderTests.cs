using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class LiftingOrderTests
{
    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];
    private static readonly OrderGroup GroupOne = new(10, 1, 1);
    private static readonly OrderGroup GroupTwo = new(20, 1, 2);
    private static readonly DateTime Noon = new(2027, 4, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void OrdersARound_ByWeightThenLotNumber()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 5, "A"), new(2, 10, 2, "B"), new(3, 10, 9, "C")];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 100m), Opener(3, 95m)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: null);

        // Assert
        order.Round.Select(e => e.Lifter.ParticipationId).ShouldBe([3, 2, 1]);
    }

    [Fact]
    public void PutsLiftersWithoutALotNumberAfterThoseWithOne_ThenByParticipation()
    {
        // Arrange
        OrderLifter[] lifters = [new(7, 10, 0, "A"), new(4, 10, 0, "B"), new(5, 10, 12, "C")];
        OrderRequest[] requests = [Opener(7, 100m), Opener(4, 100m), Opener(5, 100m)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: null);

        // Assert
        order.Round.Select(e => e.Lifter.ParticipationId).ShouldBe([5, 4, 7]);
    }

    [Fact]
    public void FinishesAGroupsThreeRounds_BeforeTheNextGroupStarts_ThenGoesToTheNextLift()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 20, 2, "B")];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 50m), Opener(1, 60m, Discipline.Bench), Opener(2, 40m, Discipline.Bench)];
        List<OrderAttempt> attempts = [];
        List<(int Group, Discipline Discipline, short Round, int Lifter)> seen = [];

        // Act
        for (int step = 0; step < 6; step++)
        {
            PlatformOrder order = LiftingOrder.Build([GroupTwo, GroupOne], Powerlifting, lifters, attempts, requests, locked: null);
            RoundEntry current = order.Current.ShouldNotBeNull();
            seen.Add((order.Position!.Group.Number, order.Position.Discipline, order.Position.Round, current.Lifter.ParticipationId));
            attempts.Add(new(current.Lifter.ParticipationId, order.Position.Discipline, order.Position.Round, current.Weight, Good: true, Noon));
        }

        PlatformOrder bench = LiftingOrder.Build([GroupTwo, GroupOne], Powerlifting, lifters, attempts, requests, locked: null);

        // Assert
        seen.ShouldBe([
            (1, Discipline.Squat, (short)1, 1), (1, Discipline.Squat, (short)2, 1), (1, Discipline.Squat, (short)3, 1),
            (2, Discipline.Squat, (short)1, 2), (2, Discipline.Squat, (short)2, 2), (2, Discipline.Squat, (short)3, 2),
        ]);
        bench.Position!.Group.ShouldBe(GroupOne);
        bench.Position.Discipline.ShouldBe(Discipline.Bench);
        bench.Position.Round.ShouldBe((short)1);
    }

    [Fact]
    public void FinishesTheFirstSession_BeforeTheSecond()
    {
        // Arrange
        OrderGroup secondSession = new(30, 2, 1);
        OrderLifter[] lifters = [new(1, 30, 1, "A"), new(2, 20, 2, "B")];
        OrderRequest[] requests = [Opener(1, 50m), Opener(2, 100m)];

        // Act
        PlatformOrder order = LiftingOrder.Build([secondSession, GroupTwo], [Discipline.Bench, Discipline.Squat], lifters, [], requests, locked: null);

        // Assert
        order.Position!.Group.ShouldBe(GroupTwo);
        order.Position.Discipline.ShouldBe(Discipline.Squat);
    }

    [Fact]
    public void SkipsAGroupWithoutLifters_AndRunsOnlyTheMeetsLifts()
    {
        // Arrange
        OrderLifter[] lifters = [new(2, 20, 2, "B")];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne, GroupTwo], [Discipline.Bench], lifters, [], [Opener(2, 80m, Discipline.Bench)], locked: null);

        // Assert
        order.Position!.Group.ShouldBe(GroupTwo);
        order.Position.Discipline.ShouldBe(Discipline.Bench);
    }

    [Fact]
    public void OrdersALifterWithoutAWeight_ByTheWeightIpfGives()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B"), new(3, 10, 3, "C")];
        OrderAttempt[] attempts = [Judged(1, 1, 181m, good: true), Judged(2, 1, 185m, good: false), Judged(3, 1, 180m, good: true)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, [], locked: null);

        // Assert
        order.Position!.Round.ShouldBe((short)2);
        order.Round.Select(e => (e.Lifter.ParticipationId, e.Weight, e.IsGiven)).ShouldBe([(3, 182.5m, true), (1, 185m, true), (2, 185m, true)]);
    }

    [Theory]
    [InlineData(100, true, 102.5)]
    [InlineData(101, true, 105)]
    [InlineData(102.5, false, 102.5)]
    public void GivesTwoAndAHalfMoreRoundedUpAfterAGoodLift_AndTheSameAfterAFailedOne(decimal last, bool good, decimal expected)
    {
        // Act
        decimal given = LiftingOrder.GivenWeight(last, good);

        // Assert
        given.ShouldBe(expected);
    }

    [Fact]
    public void ReordersARoundAtOnce_WhenAWeightIsTypedForIt()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderAttempt[] attempts = [Judged(1, 1, 100m, good: true), Judged(2, 1, 100m, good: true)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, [new(1, Discipline.Squat, 2, 110m)], locked: null);

        // Assert
        order.Round.Select(e => e.Lifter.ParticipationId).ShouldBe([2, 1]);
        order.Round[1].IsGiven.ShouldBeFalse();
    }

    [Fact]
    public void KeepsTheLockedLifterCurrent_WhateverWeightIsTyped()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderRequest[] requests = [Opener(1, 120m), Opener(2, 100m)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: new LiftSlot(1, Discipline.Squat, 1));

        // Assert
        order.Current!.Lifter.ParticipationId.ShouldBe(1);
        order.Round[1].Lifter.ParticipationId.ShouldBe(2);
    }

    [Fact]
    public void IgnoresALockForAnotherRound()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderRequest[] requests = [Opener(1, 120m), Opener(2, 100m)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: new LiftSlot(1, Discipline.Squat, 2));

        // Assert
        order.Current!.Lifter.ParticipationId.ShouldBe(2);
    }

    [Fact]
    public void LeavesALifterWithoutAnOpenerOutOfTheOrder_AndHoldsTheLiftUntilOneIsTyped()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderAttempt[] attempts = [Judged(1, 1, 100m, good: true)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, [Opener(1, 100m)], locked: null);

        // Assert
        order.Position!.Round.ShouldBe((short)1);
        order.Round.ShouldBeEmpty();
        order.MissingOpeners.ShouldHaveSingleItem().ParticipationId.ShouldBe(2);
    }

    [Fact]
    public void KeepsALifterWithThreeFailedAttempts_InTheOrderOfLaterLifts()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A")];
        OrderAttempt[] attempts = [Judged(1, 1, 100m, good: false), Judged(1, 2, 100m, good: false), Judged(1, 3, 100m, good: false)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, [Opener(1, 60m, Discipline.Bench)], locked: null);

        // Assert
        order.Position!.Discipline.ShouldBe(Discipline.Bench);
        order.Current!.Lifter.ParticipationId.ShouldBe(1);
    }

    [Fact]
    public void LetsTheLastLifterInARoundFollowThemselves()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A")];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [Judged(1, 1, 100m, good: true)], [Opener(1, 100m)], locked: null);

        // Assert
        order.Position!.Round.ShouldBe((short)2);
        order.Current!.Lifter.ParticipationId.ShouldBe(1);
    }

    [Fact]
    public void ListsLiftersMarkedAtTheTableWithoutANextWeight_OldestMarkFirst()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B"), new(3, 10, 3, "C")];
        OrderAttempt[] attempts =
        [
            new(1, Discipline.Squat, 1, 100m, true, Noon.AddSeconds(30)),
            new(2, Discipline.Squat, 1, 100m, false, Noon),
            new(3, Discipline.Squat, 1, 100m, true, JudgedAt: null),
        ];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, [], locked: null);

        // Assert
        order.PendingWeights.Select(p => (p.Lifter.ParticipationId, p.GivenWeight)).ShouldBe([(2, 100m), (1, 102.5m)]);
    }

    [Fact]
    public void ListsTheWeightsInForTheNextRound_WithMissingOnesLast()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B"), new(3, 10, 3, "C")];
        OrderAttempt[] attempts = [Judged(1, 1, 100m, good: true), Judged(2, 1, 100m, good: true)];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 100m), Opener(3, 110m), new(2, Discipline.Squat, 2, 105m)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, requests, locked: null);

        // Assert
        order.NextRound.Select(e => (e.Lifter.ParticipationId, e.Weight)).ShouldBe([(2, (decimal?)105m), (1, null)]);
    }

    [Fact]
    public void IsFinished_WhenEveryLiftIsMarked()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A")];
        OrderAttempt[] attempts = [Judged(1, 1, 80m, true, Discipline.Bench), Judged(1, 2, 85m, true, Discipline.Bench), Judged(1, 3, 90m, true, Discipline.Bench)];

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], [Discipline.Bench], lifters, attempts, [], locked: null);

        // Assert
        order.Position.ShouldBeNull();
        order.Current.ShouldBeNull();
    }

    [Fact]
    public void CountsASkippedRoundAsDone_AndGivesTheNextRoundTheSkippedWeight()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 110m)];
        OrderActions actions = OrderActions.None with { Skips = [new OrderSkip(1, Discipline.Squat, 1, 100m, Noon)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [Judged(2, 1, 110m, good: true)], requests, locked: null, actions);

        // Assert
        order.Position!.Round.ShouldBe((short)2);
        order.Current!.Lifter.ParticipationId.ShouldBe(1);
        order.Current.Weight.ShouldBe(100m);
        order.Current.IsGiven.ShouldBeTrue();
    }

    [Fact]
    public void LeavesOutAWithdrawnLifter_FromEveryLaterRound()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 110m)];
        OrderActions actions = OrderActions.None with { Withdrawn = new HashSet<int> { 1 } };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: null, actions);

        // Assert
        order.Round.ShouldHaveSingleItem().Lifter.ParticipationId.ShouldBe(2);
    }

    [Fact]
    public void LeavesOutAWithdrawnLifterWithoutAnOpener_FromTheMissingOpeners()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderActions actions = OrderActions.None with { Withdrawn = new HashSet<int> { 1 } };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], [Opener(2, 110m)], locked: null, actions);

        // Assert
        order.MissingOpeners.ShouldBeEmpty();
    }

    [Fact]
    public void PutsAnExtraAttempt_AfterEveryoneElseDueInTheRound()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B"), new(3, 10, 3, "C")];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 110m), Opener(3, 120m)];
        OrderActions actions = OrderActions.None with { Extras = [new OrderExtra(1, Discipline.Squat, 1, AtOnce: false)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: null, actions);

        // Assert
        order.Round.Select(e => e.Lifter.ParticipationId).ShouldBe([2, 3, 1]);
    }

    [Fact]
    public void PutsAnExtraAttemptFirst_WhenItFollowsAtOnce()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B"), new(3, 10, 3, "C")];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 110m), Opener(3, 120m)];
        OrderActions actions = OrderActions.None with { Extras = [new OrderExtra(3, Discipline.Squat, 1, AtOnce: true)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: null, actions);

        // Assert
        order.Round.Select(e => e.Lifter.ParticipationId).ShouldBe([3, 1, 2]);
    }

    [Fact]
    public void ListsASkippedRoundAmongPendingWeights_WithTheSkippedWeightAsTheGivenOne()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderRequest[] requests = [Opener(1, 100m), Opener(2, 110m)];
        OrderActions actions = OrderActions.None with { Skips = [Skipped(1, 1, 100m)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: null, actions);

        // Assert
        PendingWeight pending = order.PendingWeights.ShouldHaveSingleItem();
        pending.ShouldSatisfyAllConditions(
            p => p.Lifter.ParticipationId.ShouldBe(1),
            p => p.Round.ShouldBe((short)2),
            p => p.LastWeight.ShouldBe(100m),
            p => p.LastGood.ShouldBeNull(),
            p => p.GivenWeight.ShouldBe(100m),
            p => p.MarkedAt.ShouldBe(Noon));
    }

    [Fact]
    public void OrdersPendingWeights_ByTheTimeOfTheMarkOrSkip_ThenByParticipation()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B"), new(3, 10, 3, "C"), new(4, 10, 4, "D")];
        OrderAttempt[] attempts =
        [
            new(2, Discipline.Squat, 1, 100m, true, Noon.AddSeconds(20)),
            new(4, Discipline.Squat, 1, 100m, true, Noon),
        ];
        OrderActions actions = OrderActions.None with
        {
            Skips = [Skipped(1, 1, 100m, Noon.AddSeconds(30)), Skipped(3, 1, 100m, Noon)],
        };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, [], locked: null, actions);

        // Assert
        order.PendingWeights.Select(p => p.Lifter.ParticipationId).ShouldBe([3, 4, 2, 1]);
    }

    [Fact]
    public void LeavesThePendingWeightEmpty_WhenTheSkippedRoundHadNoWeight()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderActions actions = OrderActions.None with { Skips = [Skipped(1, 1, weight: null)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], [Opener(2, 110m)], locked: null, actions);

        // Assert
        PendingWeight pending = order.PendingWeights.ShouldHaveSingleItem();
        pending.LastWeight.ShouldBeNull();
        pending.GivenWeight.ShouldBeNull();
    }

    [Fact]
    public void ListsNoPendingWeight_AfterASkipInRoundThree()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderAttempt[] attempts = [Judged(1, 1, 100m, good: true), Judged(1, 2, 105m, good: true)];
        OrderActions actions = OrderActions.None with { Skips = [Skipped(1, 3, 107.5m)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, attempts, [], locked: null, actions);

        // Assert
        order.PendingWeights.ShouldBeEmpty();
    }

    [Fact]
    public void ListsNoPendingWeightAfterASkip_OnceTheNextRoundHasAWeight()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A")];
        OrderRequest[] requests = [Opener(1, 100m), new(1, Discipline.Squat, 2, 105m)];
        OrderActions actions = OrderActions.None with { Skips = [Skipped(1, 1, 100m)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], requests, locked: null, actions);

        // Assert
        order.PendingWeights.ShouldBeEmpty();
    }

    [Fact]
    public void CountsTheAttempt_WhenARoundHasBothAnAttemptAndASkip()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A")];
        OrderActions actions = OrderActions.None with { Skips = [Skipped(1, 1, 90m, Noon.AddMinutes(1))] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [Judged(1, 1, 100m, good: true)], [], locked: null, actions);

        // Assert
        PendingWeight pending = order.PendingWeights.ShouldHaveSingleItem();
        pending.LastWeight.ShouldBe(100m);
        pending.LastGood.ShouldBe(true);
        pending.MarkedAt.ShouldBe(Noon);
    }

    [Fact]
    public void ListsALifterWithoutAWeightWhoIsDue_AmongTheMissingOnesOnly()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A")];
        OrderActions actions = OrderActions.None with { Skips = [Skipped(1, 1, weight: null)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], [], locked: null, actions);

        // Assert
        order.Position!.Round.ShouldBe((short)2);
        order.MissingOpeners.ShouldHaveSingleItem().ParticipationId.ShouldBe(1);
        order.PendingWeights.ShouldBeEmpty();
    }

    [Fact]
    public void ListsALifterSkippedInTheCurrentRound_AsMissingAWeightForTheNext()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, 10, 1, "A"), new(2, 10, 2, "B")];
        OrderActions actions = OrderActions.None with { Skips = [Skipped(1, 1, 100m)] };

        // Act
        PlatformOrder order = LiftingOrder.Build([GroupOne], Powerlifting, lifters, [], [Opener(1, 100m), Opener(2, 110m)], locked: null, actions);

        // Assert
        order.NextRound.Select(e => (e.Lifter.ParticipationId, e.Weight)).ShouldBe([(1, null)]);
    }

    private static OrderSkip Skipped(int participationId, short round, decimal? weight, DateTime? at = null) =>
        new(participationId, Discipline.Squat, round, weight, at ?? Noon);

    private static OrderRequest Opener(int participationId, decimal weight, Discipline discipline = Discipline.Squat) =>
        new(participationId, discipline, 1, weight);

    private static OrderAttempt Judged(int participationId, short round, decimal weight, bool good, Discipline discipline = Discipline.Squat) =>
        new(participationId, discipline, round, weight, good, Noon);
}
