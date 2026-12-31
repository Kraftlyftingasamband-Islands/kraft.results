using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class GetMeetParticipationsTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly HttpClient _meetOperator = fixture.Factory!.CreateClient();
    private readonly HttpClient _signedInUser = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly string _suffix = UniqueShortCode.Next();
    private readonly List<string> _athleteSlugs = [];
    private int _meetId;
    private string _meetSlug = string.Empty;
    private string _charlieFullName = string.Empty;
    private string _deltaFullName = string.Empty;
    private string _bobFullName = string.Empty;
    private string _annaFullName = string.Empty;
    private int _charlieParticipationId;
    private int _deltaParticipationId;
    private int _bobParticipationId;
    private int _annaParticipationId;
    private int _logoParticipationId;

    public async ValueTask InitializeAsync()
    {
        await PreparationTestApi.SignInAsOperatorAsync(_meetOperator);

        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder()
            .WithIsRaw(true)
            .Build();

        HttpResponseMessage createResponse = await _authorizedHttpClient.PostAsJsonAsync(
            "/meets", meetCommand, CancellationToken.None);
        createResponse.EnsureSuccessStatusCode();

        _meetSlug = createResponse.Headers.Location!.ToString().TrimStart('/');

        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>(
            $"/meets/{_meetSlug}", CancellationToken.None);
        _meetId = details!.MeetId;

        string charlieSlug = await CreateAthleteAsync("Charlie", $"Test{_suffix}");
        string deltaSlug = await CreateAthleteAsync("Delta", $"Test{_suffix}");
        string bobSlug = await CreateAthleteAsync("Bob", $"Test{_suffix}");
        string annaSlug = await CreateAthleteAsync("Anna", $"Test{_suffix}");

        _charlieFullName = $"Charlie Test{_suffix}";
        _deltaFullName = $"Delta Test{_suffix}";
        _bobFullName = $"Bob Test{_suffix}";
        _annaFullName = $"Anna Test{_suffix}";

        _charlieParticipationId = await AddParticipantAsync(charlieSlug);
        _deltaParticipationId = await AddParticipantAsync(deltaSlug);
        _bobParticipationId = await AddParticipantAsync(bobSlug);
        _annaParticipationId = await AddParticipantAsync(annaSlug);

        // Charlie: Total=570 (195+125+250), BodyWeight=82.0 → Place=1 (added first, lower ParticipationId)
        await RecordFullTotalAsync(_charlieParticipationId, 195.0m, 125.0m, 250.0m);

        // Delta: Total=570 (195+125+250), BodyWeight=82.0 → Place=2 (added second, higher ParticipationId)
        await RecordFullTotalAsync(_deltaParticipationId, 195.0m, 125.0m, 250.0m);

        // Bob: Total=500 (170+110+220), BodyWeight=82.0 → Place=3
        await RecordFullTotalAsync(_bobParticipationId, 170.0m, 110.0m, 220.0m);

        // Anna: 3 failed squats → Disqualified=true, Place=0
        await RecordAttempt(_annaParticipationId, Discipline.Squat, 1, 100.0m, false);
        await RecordAttempt(_annaParticipationId, Discipline.Squat, 2, 100.0m, false);
        await RecordAttempt(_annaParticipationId, Discipline.Squat, 3, 100.0m, false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_logoParticipationId != 0)
        {
            await _authorizedHttpClient.DeleteAsync(
                $"/meets/{_meetId}/participants/{_logoParticipationId}",
                CancellationToken.None);

            // Reset the logo that was seeded via SQL — no write endpoint exists for LogoImageFilename
            await fixture.ExecuteSqlAsync(
                $"UPDATE Teams SET LogoImageFilename = NULL WHERE TeamId = {TestSeedConstants.Club.Id}");
        }

        if (_meetId != 0)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{_meetSlug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
        _meetOperator.Dispose();
        _signedInUser.Dispose();
    }

    [Fact]
    public async Task ReturnsOk()
    {
        // Arrange

        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PlacedParticipantsAppearBeforeDisqualified()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.Count.ShouldBe(4);

        List<MeetParticipation> placed = participations
            .Where(p => p.Rank > 0)
            .ToList();
        List<MeetParticipation> unplaced = participations
            .Where(p => p.Rank <= 0)
            .ToList();

        int lastPlacedIndex = participations.IndexOf(placed[^1]);
        int firstUnplacedIndex = participations.IndexOf(unplaced[0]);

        lastPlacedIndex.ShouldBeLessThan(firstUnplacedIndex);
    }

    [Fact]
    public async Task DisqualifiedParticipantAppearsLast()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation last = participations[^1];
        last.Disqualified.ShouldBeTrue();
        last.Athlete.ShouldBe(_annaFullName);
    }

    [Fact]
    public async Task RanksParticipantsByTotal_ThenByBodyWeight_ThenByLotNo()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        List<MeetParticipation> placed = participations
            .Where(p => p.Rank > 0)
            .ToList();
        placed.Count.ShouldBe(3);

        // Charlie and Delta have the same total (570), so they occupy ranks 1 and 2 in insertion order
        placed[0].Rank.ShouldBe(1);
        placed[1].Rank.ShouldBe(2);

        // Bob has a lower total (500) and gets rank 3
        placed[2].Rank.ShouldBe(3);
        placed[2].Athlete.ShouldBe(_bobFullName);
    }

    [Fact]
    public async Task PointsRank_WhenPointsAndBodyWeightTie_LowerParticipationIdRanksFirst()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.ShouldSatisfyAllConditions(
            () => participations.Single(p => p.ParticipationId == _charlieParticipationId).PointsRank.ShouldBe(1),
            () => participations.Single(p => p.ParticipationId == _deltaParticipationId).PointsRank.ShouldBe(2),
            () => participations.Single(p => p.ParticipationId == _bobParticipationId).PointsRank.ShouldBe(3));
    }

    [Fact]
    public async Task PointsRank_IsNullForDisqualifiedParticipant()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.Single(p => p.ParticipationId == _annaParticipationId).PointsRank.ShouldBeNull();
    }

    [Fact]
    public async Task AgeCategoryPlace_IsNull_AtMeetThatRanksEachAgeCategoryAlone()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        participations.ShouldAllBe(p => p.AgeCategoryPlace == null);
    }

    [Fact]
    public async Task ParticipationsAreOrderedByRankAscending()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        List<MeetParticipation> placed = participations
            .Where(p => p.Rank > 0)
            .ToList();
        List<int> ranks = placed
            .Select(p => p.Rank)
            .ToList();
        ranks.ShouldBe(ranks.OrderBy(r => r).ToList());
    }

    [Fact]
    public async Task DisqualifiedFieldIsTrueForDisqualifiedParticipant()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation disqualified = participations.Single(p => p.Athlete == _annaFullName);
        disqualified.Disqualified.ShouldBeTrue();
    }

    [Fact]
    public async Task AgeCategoryIsTranslatedToIcelandic()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation participation = participations.First(p => p.Athlete == _charlieFullName);
        participation.AgeCategory.ShouldBe("Opinn flokkur");
        participation.AgeCategorySlug.ShouldBe("open");
    }

    [Fact]
    public async Task DisqualifiedFieldIsFalseForPlacedParticipant()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation placed = participations.First(p => p.Athlete == _bobFullName);
        placed.Disqualified.ShouldBeFalse();
    }

    [Fact]
    public async Task NonDisqualifiedParticipant_IpfPointsAreCalculatedFromTotal()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation participation = participations.First(p => p.Athlete == _deltaFullName);
        participation.IpfPoints.ShouldBeGreaterThan(78m);
        participation.IpfPoints.ShouldBeLessThan(83m);
    }

    [Fact]
    public async Task DisqualifiedParticipant_IpfPointsAreZero()
    {
        // Arrange

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation participation = participations.Single(p => p.Athlete == _annaFullName);
        participation.IpfPoints.ShouldBe(0m);
    }

    [Fact]
    public async Task WhenTeamHasLogo_ClubLogoImageFilenameIsProjected()
    {
        // Arrange — seed a logo filename onto the seeded team via SQL (no write endpoint for LogoImageFilename)
        const string LogoFilename = "test-logo.png";

        await fixture.ExecuteSqlAsync(
            $"UPDATE Teams SET LogoImageFilename = {LogoFilename} WHERE TeamId = {TestSeedConstants.Club.Id}");

        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _authorizedHttpClient, TestSeedConstants.Athlete.Slug, TestSeedConstants.Club.Id, _meetId);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(TestSeedConstants.Athlete.Slug)
            .WithBodyWeight(80.5m)
            .WithAgeCategorySlug("open")
            .Build();

        HttpResponseMessage addResponse = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{_meetId}/participants", command, CancellationToken.None);
        addResponse.EnsureSuccessStatusCode();

        AddParticipantResponse? added = await addResponse.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _logoParticipationId = added!.ParticipationId;

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation logoParticipation = participations.Single(p => p.ParticipationId == _logoParticipationId);
        logoParticipation.ClubLogoImageFilename.ShouldBe(LogoFilename);
    }

    [Fact]
    public async Task WhenTeamHasNoLogo_ClubLogoImageFilenameIsNull()
    {
        // Arrange — participants seeded in InitializeAsync use no team (teamId = null)

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation noLogoParticipation = participations.First(p => p.Athlete == _charlieFullName);
        noLogoParticipation.ClubLogoImageFilename.ShouldBeNull();
    }

    [Fact]
    public async Task Country_IsTheAthletesCountry()
    {
        // Arrange — athletes seeded in InitializeAsync use the default country, Iceland

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation charlie = participations.Single(p => p.Athlete == _charlieFullName);
        charlie.Country.ShouldBe(new ParticipationCountry("ISL", "IS", "Ísland"));
    }

    [Fact]
    public async Task Country_IsTheAthletesCountry_WhenTheClubIsFromAnotherCountry()
    {
        // Arrange
        int participationId = await AddNorwegianParticipantForIcelandicClubAsync();

        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);

        // Assert
        participations.ShouldNotBeNull();
        MeetParticipation norwegian = participations.Single(p => p.ParticipationId == participationId);
        norwegian.Club.ShouldBe(TestSeedConstants.Club.TitleShort);
        norwegian.Country.ShouldBe(new ParticipationCountry("NOR", "NO", "Noregur"));
    }

    [Fact]
    public async Task SingleParticipation_Country_IsTheAthletesCountry_WhenTheClubIsFromAnotherCountry()
    {
        // Arrange
        int participationId = await AddNorwegianParticipantForIcelandicClubAsync();

        // Act
        MeetParticipation? participation = await _authorizedHttpClient.GetFromJsonAsync<MeetParticipation>(
            $"/meets/{_meetId}/participations/{participationId}", CancellationToken.None);

        // Assert
        participation.ShouldNotBeNull();
        participation.Club.ShouldBe(TestSeedConstants.Club.TitleShort);
        participation.Country.ShouldBe(new ParticipationCountry("NOR", "NO", "Noregur"));
    }

    [Fact]
    public async Task WeightCategoryMaxWeight_IsTheUpperLimitOfTheClass()
    {
        // Act
        List<MeetParticipation>? participations = await _unauthorizedHttpClient.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{_meetSlug}/participations", CancellationToken.None);
        MeetParticipation? single = await _authorizedHttpClient.GetFromJsonAsync<MeetParticipation>(
            $"/meets/{_meetId}/participations/{_bobParticipationId}", CancellationToken.None);

        // Assert
        MeetParticipation listed = participations.ShouldNotBeNull().Single(p => p.ParticipationId == _bobParticipationId);
        listed.WeightCategory.ShouldBe("83");
        listed.WeightCategoryMaxWeight.ShouldBe(83m);
        single.ShouldNotBeNull().WeightCategoryMaxWeight.ShouldBe(83m);
    }

    [Fact]
    public async Task BodyWeight_IsWithheldFromAnAnonymousReader_AfterTheWeighIn()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(groups: 1);

        // Act
        List<decimal?> bodyWeights = await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters);

        // Assert
        bodyWeights.ShouldBe([null, null]);
    }

    [Fact]
    public async Task BodyWeight_IsPublic_OnceAnotherLifterOfTheSessionIsCalled()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(groups: 2);
        List<decimal?> stored = await BodyWeightsAsync(_authorizedHttpClient, meet, lifters);

        // Act
        await CallCurrentLifterAsync(meet, lifters[0]);

        // Assert
        stored.ShouldAllBe(w => w > 0m);
        (await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters)).ShouldBe(stored);
    }

    [Fact]
    public async Task BodyWeight_IsWithheldAgain_WhenTheOnlyCallIsUndone()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(groups: 1);
        await CallCurrentLifterAsync(meet, lifters[0]);

        // Act
        (await _meetOperator.PostAsync($"/meets/{meet}/platforms/1/undo", null, CancellationToken.None)).EnsureSuccessStatusCode();

        // Assert
        (await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters)).ShouldBe([null, null]);
    }

    [Fact]
    public async Task BodyWeight_IsWithheldForALaterSession_WhileTheFirstLifts()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(groups: 2);
        PreparationGroup second = (await PreparationTestApi.ReadAsync(_meetOperator, meet)).Sessions.Single().Groups[1];
        (await PreparationTestApi.ChangeGroupAsync(_meetOperator, meet, second.GroupId, second.PlatformId, sessionId: null)).EnsureSuccessStatusCode();

        // Act
        await CallCurrentLifterAsync(meet, lifters[0]);

        // Assert
        List<decimal?> bodyWeights = await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters);
        bodyWeights[0].ShouldNotBeNull();
        bodyWeights[1].ShouldBeNull();
    }

    [Fact]
    public async Task BodyWeight_IsWithheldForAnotherPlatformOfTheSession_WhileTheFirstLifts()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(groups: 2);
        PreparationSession session = (await PreparationTestApi.ReadAsync(_meetOperator, meet)).Sessions.Single();
        int platformId = await PreparationTestApi.AddPlatformAsync(_meetOperator, meet);
        (await PreparationTestApi.ChangeGroupAsync(_meetOperator, meet, session.Groups[1].GroupId, platformId, session.SessionId)).EnsureSuccessStatusCode();

        // Act
        await CallCurrentLifterAsync(meet, lifters[0]);

        // Assert
        List<decimal?> bodyWeights = await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters);
        bodyWeights[0].ShouldNotBeNull();
        bodyWeights[1].ShouldBeNull();
    }

    [Fact]
    public async Task BodyWeight_IsWithheldWithoutAGroup_UntilTheLiftersOwnFirstAttempt()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await WeighedInMeetAsync(groups: 1);
        (await _meetOperator.PutAsJsonAsync(
            $"/meets/{meet}/preparation/lifters/group", new MoveLiftersCommand([lifters[1].Slug], GroupId: null), CancellationToken.None)).EnsureSuccessStatusCode();
        await CallCurrentLifterAsync(meet, lifters[0]);
        List<decimal?> whileOthersLift = await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters);

        // Act
        await RecordAttemptAtAsync(meet, lifters[1].ParticipationId, good: true);

        // Assert
        whileOthersLift[0].ShouldNotBeNull();
        whileOthersLift[1].ShouldBeNull();
        (await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters))[1].ShouldNotBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BodyWeight_IsWithheldInAMeetWithoutGroups_UntilTheLiftersOwnFirstAttempt(bool good)
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await MeetWithoutGroupsAsync();
        List<decimal?> beforeLifting = await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters);

        // Act
        await RecordAttemptAtAsync(meet, lifters[0].ParticipationId, good);

        // Assert
        beforeLifting.ShouldBe([null, null]);
        (await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters)).ShouldBe([80m, null]);
    }

    [Fact]
    public async Task BodyWeight_IsWithheldUntilTheMeetsLastDayHasPassed()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await MeetWithoutGroupsAsync();
        DateOnly today = NominationTestApi.Today;
        await PreparationTestApi.MoveMeetAsync(_authorizedHttpClient, meet, today.AddDays(-1), today);
        List<decimal?> onTheLastDay = await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters);

        // Act
        await PreparationTestApi.MoveMeetAsync(_authorizedHttpClient, meet, today.AddDays(-2), today.AddDays(-1));

        // Assert
        onTheLastDay.ShouldBe([null, null]);
        (await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters)).ShouldBe([80m, 81m]);
    }

    [Fact]
    public async Task BodyWeight_IsReturned_ForAFinishedMeetWithUnknownBodyWeights()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await MeetWithoutGroupsAsync(startsInDays: -1);

        // Act
        await fixture.ExecuteSqlAsync($"UPDATE Meets SET ShowBodyWeight = 0 WHERE Slug = {meet}");

        // Assert
        (await BodyWeightsAsync(_unauthorizedHttpClient, meet, lifters)).ShouldBe([80m, 81m]);
    }

    [Fact]
    public async Task BodyWeight_IsReturnedToThoseWhoManageTheMeet_BeforeAndAfterItsLastDay()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await MeetWithoutGroupsAsync();
        List<decimal?> adminBefore = await BodyWeightsAsync(_authorizedHttpClient, meet, lifters);
        List<decimal?> operatorBefore = await BodyWeightsAsync(_meetOperator, meet, lifters);

        // Act
        await NominationTestApi.MoveMeetAsync(_authorizedHttpClient, meet, startsInDays: -1);

        // Assert
        adminBefore.ShouldBe([80m, 81m]);
        operatorBefore.ShouldBe([80m, 81m]);
        (await BodyWeightsAsync(_authorizedHttpClient, meet, lifters)).ShouldBe([80m, 81m]);
        (await BodyWeightsAsync(_meetOperator, meet, lifters)).ShouldBe([80m, 81m]);
    }

    [Fact]
    public async Task BodyWeight_IsWithheldFromASignedInUserWhoDoesNotManageMeets()
    {
        // Arrange
        (string meet, List<LiveLifter> lifters) = await MeetWithoutGroupsAsync();

        // Act
        List<decimal?> bodyWeights = await BodyWeightsAsync(_signedInUser, meet, lifters);

        // Assert
        bodyWeights.ShouldBe([null, null]);
    }

    private static async Task<List<decimal?>> BodyWeightsAsync(HttpClient client, string meet, List<LiveLifter> lifters)
    {
        List<MeetParticipation>? participations = await client.GetFromJsonAsync<List<MeetParticipation>>(
            $"/meets/{meet}/participations", CancellationToken.None);

        return [.. lifters.Select(l => participations.ShouldNotBeNull().Single(p => p.ParticipationId == l.ParticipationId).BodyWeight)];
    }

    // A meet ongoing today with two lifters weighed in under "Vigtun"; the first is called first.
    private Task<(string Meet, List<LiveLifter> Lifters)> WeighedInMeetAsync(int groups) =>
        LivePlatformTestApi.RunningMeetAsync(_authorizedHttpClient, _meetOperator, [[100m, 60m, 120m], [110m, 65m, 130m]], groups);

    // Two lifters weighed in on the results page at 80 and 81 kg.
    private async Task<(string Meet, List<LiveLifter> Lifters)> MeetWithoutGroupsAsync(int startsInDays = 0)
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_authorizedHttpClient);
        string meet = await NominationTestApi.CreateMeetAsync(_authorizedHttpClient, startsInDays, opensInDays: null);
        List<LiveLifter> lifters = [];

        foreach (decimal bodyWeight in new[] { 80m, 81m })
        {
            string slug = await NominationTestApi.CreateLifterAsync(_authorizedHttpClient, clubId);
            HttpResponseMessage response = await NominationTestApi.WeighInAsync(_authorizedHttpClient, meet, slug, bodyWeight, "open");
            response.EnsureSuccessStatusCode();
            AddParticipantResponse? added = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
            lifters.Add(new LiveLifter(slug, added!.ParticipationId));
        }

        return (meet, lifters);
    }

    // "Stöng tilbúin" for the first lifter of platform 1.
    private async Task CallCurrentLifterAsync(string meet, LiveLifter expected)
    {
        PlatformState state = (await _meetOperator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;
        state.Current.ShouldNotBeNull().ParticipationId.ShouldBe(expected.ParticipationId);
        LiftCommand command = new(expected.ParticipationId, state.Position!.Discipline, state.Position.Round);
        (await _meetOperator.PostAsJsonAsync($"/meets/{meet}/platforms/1/bar-ready", command, CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private async Task RecordAttemptAtAsync(string meet, int participationId, bool good)
    {
        int meetId = await NominationTestApi.MeetIdAsync(_authorizedHttpClient, meet);
        (await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/{(int)Discipline.Squat}/1",
            new RecordAttemptCommandBuilder().WithWeight(100m).WithGood(good).Build(),
            CancellationToken.None)).EnsureSuccessStatusCode();
    }

    private async Task<int> AddNorwegianParticipantForIcelandicClubAsync()
    {
        string athleteSlug = await CreateAthleteAsync("Kari", $"Norway{_suffix}", "NOR");

        await ClubHistorySeeding.GiveClubAtMeetAsync(fixture, _authorizedHttpClient, athleteSlug, TestSeedConstants.Club.Id, _meetId);

        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(82.0m)
            .WithAgeCategorySlug("open")
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{_meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        return result!.ParticipationId;
    }

    private async Task<string> CreateAthleteAsync(string firstName, string lastName, string countryCode = "ISL")
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .WithCountryCode(countryCode)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            "/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private async Task<int> AddParticipantAsync(string athleteSlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(82.0m)
            .WithAgeCategorySlug("open")
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(
            $"/meets/{_meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content
            .ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);

        return result!.ParticipationId;
    }

    private async Task RecordFullTotalAsync(int participationId, decimal squat, decimal bench, decimal deadlift)
    {
        await RecordAttempt(participationId, Discipline.Squat, 1, squat, true);
        await RecordAttempt(participationId, Discipline.Bench, 1, bench, true);
        await RecordAttempt(participationId, Discipline.Deadlift, 1, deadlift, true);
    }

    private async Task RecordAttempt(
        int participationId,
        Discipline discipline,
        int round,
        decimal weight,
        bool good)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder()
            .WithWeight(weight)
            .WithGood(good)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync(
            $"/meets/{_meetId}/participants/{participationId}/attempts/{(int)discipline}/{round}",
            command,
            CancellationToken.None);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
