using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Nominations;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Nominations;

public sealed class NominationRulesTests
{
    private static readonly DateOnly MeetDate = new(2027, 2, 6);

    [Fact]
    public void Championship_RequiresIcelandicClubsFromThreeMonthsBefore()
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(isChampionship: true), Candidate(joinedOn: new DateOnly(2026, 11, 7)));

        // Assert
        check.Refusals.Select(r => r.Code).ShouldBe([ErrorCodes.NominationsMembershipTooShort]);
        check.MemberRequiredFrom.ShouldBe(new DateOnly(2026, 11, 6));
        check.JoinedOn.ShouldBe(new DateOnly(2026, 11, 7));
    }

    [Fact]
    public void Championship_AcceptsLifterWhoJoinedOnRequiredDay()
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(isChampionship: true), Candidate(joinedOn: new DateOnly(2026, 11, 6)));

        // Assert
        check.Status.ShouldBe(ClubLifterStatus.Registrable);
    }

    [Fact]
    public void OrdinaryMeet_RequiresOneMonth()
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(), Candidate(joinedOn: new DateOnly(2027, 1, 6)));

        // Assert
        check.Status.ShouldBe(ClubLifterStatus.Registrable);
        check.MemberRequiredFrom.ShouldBe(new DateOnly(2027, 1, 6));
    }

    [Fact]
    public void JoiningDate_IsStartOfLatestRunOfIcelandicClubs()
    {
        // Arrange
        NominationClubSpell[] history =
        [
            new(new DateOnly(2020, 1, 1), IsIcelandic: true),
            new(new DateOnly(2022, 1, 1), IsIcelandic: false),
            new(new DateOnly(2024, 1, 1), IsIcelandic: true),
            new(new DateOnly(2026, 12, 1), IsIcelandic: true),
            new(new DateOnly(2027, 3, 1), IsIcelandic: false),
        ];

        // Act
        DateOnly? joinedOn = NominationRules.JoinedIcelandicClubsOn(history, MeetDate);

        // Assert
        joinedOn.ShouldBe(new DateOnly(2024, 1, 1));
    }

    [Fact]
    public void LacksKennitala_WhenOnlyKennitalaAndDateOfBirthAreMissing()
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(), Candidate(withoutDateOfBirth: true, hasKennitala: false));

        // Assert
        check.Status.ShouldBe(ClubLifterStatus.LacksKennitala);
        check.Refusals.Select(r => r.Code).ShouldBe([ErrorCodes.NominationsDateOfBirthMissing, ErrorCodes.NominationsKennitalaMissing]);
    }

    [Fact]
    public void Refused_WhenAnotherRuleFailsBesideKennitala()
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(), Candidate(hasKennitala: false, banned: true));

        // Assert
        check.Status.ShouldBe(ClubLifterStatus.Refused);
    }

    [Theory]
    [InlineData(2014, true)]
    [InlineData(2013, false)]
    public void TooYoung_WhenTurningThirteenOrYoungerInMeetYear(int birthYear, bool refused)
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(), Candidate(dateOfBirth: new DateOnly(birthYear, 12, 31)));

        // Assert
        check.Refusals.Any(r => r.Code == ErrorCodes.NominationsTooYoung).ShouldBe(refused);
    }

    [Fact]
    public void EligibleAgeCategories_AreLimitedToMeetsAgeGroups()
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(ageGroups: MeetAgeGroups.Juniors), Candidate(dateOfBirth: new DateOnly(2011, 5, 1)));

        // Assert
        check.EligibleAgeCategorySlugs.ShouldBe(["subjunior", "junior"]);
    }

    [Fact]
    public void AgeGroupNotOffered_WhenNoEligibleCategoryIsInMeetsGroups()
    {
        // Act
        NominationCheck check = NominationRules.Check(Meet(ageGroups: MeetAgeGroups.Masters), Candidate(dateOfBirth: new DateOnly(1995, 5, 1)));

        // Assert
        check.Refusals.Select(r => r.Code).ShouldBe([ErrorCodes.NominationsAgeGroupNotOffered]);
    }

    [Theory]
    [InlineData("2027-01-05", NominationWindow.NotOpenYet)]
    [InlineData("2027-01-06", NominationWindow.Open)]
    [InlineData("2027-01-16", NominationWindow.Open)]
    [InlineData("2027-01-17", NominationWindow.Closed)]
    public void Window_RunsFromOpeningDayThroughDeadline(string today, NominationWindow expected)
    {
        // Act
        NominationWindow window = Meet().WindowOn(DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture));

        // Assert
        window.ShouldBe(expected);
    }

    [Fact]
    public void Window_IsNotTaken_ForInternationalMeet()
    {
        // Act
        NominationWindow window = (Meet() with { IsInternational = true }).WindowOn(new DateOnly(2027, 1, 10));

        // Assert
        window.ShouldBe(NominationWindow.NotTaken);
    }

    private static NominationMeet Meet(bool isChampionship = false, MeetAgeGroups ageGroups = MeetAgeGroups.None) =>
        new(1, MeetDate, isChampionship, IsInternational: false, ageGroups, RegistrationOpensOn: new DateOnly(2027, 1, 6));

    private static NominationCandidate Candidate(
        DateOnly? joinedOn = null,
        DateOnly? dateOfBirth = null,
        bool withoutDateOfBirth = false,
        bool hasKennitala = true,
        bool banned = false) =>
        new(
            withoutDateOfBirth ? null : dateOfBirth ?? new DateOnly(1995, 5, 1),
            hasKennitala,
            [new NominationClubSpell(joinedOn ?? new DateOnly(2020, 1, 1), IsIcelandic: true)],
            banned ? [new NominationBan(MeetDate, MeetDate)] : [],
            HasParticipation: false,
            HasActiveNomination: false);
}
