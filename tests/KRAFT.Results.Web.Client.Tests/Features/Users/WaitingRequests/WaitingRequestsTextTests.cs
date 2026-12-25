using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

public sealed class WaitingRequestsTextTests
{
    private static readonly UnseenAnswer Registration = new(
        UnseenAnswerKind.Registered, "bikar-2027", "Bikarmeistaramót", new DateOnly(2027, 3, 20), "Opinn flokkur", "69", null, null, "anna-jonsdottir", null);

    [Theory]
    [InlineData(false, 0, 0, "Opna valmynd")]
    [InlineData(false, 4, 0, "Opna valmynd, 4 beiðnir bíða")]
    [InlineData(false, 1, 0, "Opna valmynd, 1 beiðni bíður")]
    [InlineData(false, 0, 1, "Opna valmynd, 1 nýtt svar")]
    [InlineData(false, 2, 3, "Opna valmynd, 2 beiðnir bíða, 3 ný svör")]
    [InlineData(true, 4, 1, "Loka valmynd")]
    public void TogglerLabel_GivesTheMeaningOfTheSum(bool isOpen, int requests, int answers, string expected) =>
        WaitingRequestsText.TogglerLabel(isOpen, requests, answers).ShouldBe(expected);

    [Theory]
    [InlineData(1, "1 beiðni bíður")]
    [InlineData(2, "2 beiðnir bíða")]
    public void Waiting_IsSingularOnlyForOne(int count, string expected) =>
        WaitingRequestsText.Waiting(count).ShouldBe(expected);

    [Theory]
    [InlineData(1, "1 nýtt svar")]
    [InlineData(2, "2 ný svör")]
    public void NewAnswers_IsSingularOnlyForOne(int count, string expected) =>
        WaitingRequestsText.NewAnswers(count).ShouldBe(expected);

    [Fact]
    public void Registered_NamesTheMeet_WithClassAndDate() =>
        (WaitingRequestsText.AnswerTitle(Registration), WaitingRequestsText.AnswerDetail(Registration))
            .ShouldBe(("Þú ert skráð(ur) á Bikarmeistaramót", "Opinn flokkur · 69 kg · 20.03.2027"));

    [Theory]
    [InlineData(UnseenAnswerKind.Declined, null, "Félagið hafnaði beiðni þinni", "Bikarmeistaramót, 20.03.2027")]
    [InlineData(UnseenAnswerKind.Declined, "Liðið er fullt", "Félagið hafnaði beiðni þinni", "Bikarmeistaramót, 20.03.2027 · Liðið er fullt")]
    [InlineData(UnseenAnswerKind.RemovedByKraft, "Ekki greitt", "KRAFT fjarlægði skráningu þína", "Bikarmeistaramót, 20.03.2027 · Ekki greitt")]
    [InlineData(UnseenAnswerKind.WithdrawnByClub, null, "Félagið afturkallaði skráningu þína", "Bikarmeistaramót, 20.03.2027")]
    public void RegistrationAnswer_NamesTheMeet_WithTheReasonWhenGiven(UnseenAnswerKind kind, string? reason, string title, string detail)
    {
        UnseenAnswer answer = Registration with { Kind = kind, Reason = reason };

        (WaitingRequestsText.AnswerTitle(answer), WaitingRequestsText.AnswerDetail(answer)).ShouldBe((title, detail));
    }

    [Fact]
    public void Lapsed_GivesTheLastDayTheClubCouldAnswer()
    {
        UnseenAnswer answer = Registration with { Kind = UnseenAnswerKind.Lapsed, AnswerBy = new DateOnly(2027, 2, 27) };

        (WaitingRequestsText.AnswerTitle(answer), WaitingRequestsText.AnswerDetail(answer))
            .ShouldBe(("Beiðnin rann út", "Bikarmeistaramót, 20.03.2027 · félagið svaraði ekki í síðasta lagi 27.02.2027"));
    }

    [Theory]
    [InlineData(UnseenAnswerKind.ClaimApproved, "Þú ert tengd(ur) við Anna Jónsdóttir")]
    [InlineData(UnseenAnswerKind.ClaimRejected, "Beiðni þinni um að vera Anna Jónsdóttir var hafnað")]
    public void ClaimAnswer_NamesTheAthlete_WithoutDetail(UnseenAnswerKind kind, string title)
    {
        UnseenAnswer answer = new(kind, null, null, null, null, null, null, null, "anna-jonsdottir", "Anna Jónsdóttir");

        (WaitingRequestsText.AnswerTitle(answer), WaitingRequestsText.AnswerDetail(answer)).ShouldBe((title, null));
    }
}
