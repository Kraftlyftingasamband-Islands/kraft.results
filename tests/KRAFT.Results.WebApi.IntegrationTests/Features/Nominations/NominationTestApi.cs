using System.Net.Http.Json;
using System.Security.Cryptography;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

internal static class NominationTestApi
{
    internal static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    // An adult who is in the open class on any meet date in the next years and not a master.
    internal static DateOnly AdultDateOfBirth() =>
        new DateOnly(Today.Year - 30, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 5 * 365));

    internal static async Task<string> CreateMeetAsync(
        HttpClient adminClient,
        int startsInDays = 30,
        int? opensInDays = -1,
        bool isChampionship = false,
        bool isInternational = false,
        MeetAgeGroups ageGroups = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters,
        int? meetTypeId = null)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithMeetTypeId(meetTypeId)
            .WithStartDate(Today.AddDays(startsInDays))
            .WithRegistrationOpensOn(opensInDays is int days ? Today.AddDays(days) : null)
            .WithIsChampionship(isChampionship)
            .WithIsInternational(isInternational)
            .WithShowTeamPoints(!isInternational)
            .WithAgeGroups(ageGroups)
            .Build();

        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return response.Headers.Location!.ToString().TrimStart('/');
    }

    // Moves an open meet to start in the given number of days, so registrations made earlier face a later deadline.
    internal static async Task MoveMeetAsync(HttpClient adminClient, string meetSlug, int startsInDays, int? meetTypeId = null)
    {
        MeetDetails meet = (await adminClient.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None))!;
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithMeetTypeId(meetTypeId)
            .WithTitle($"Moved {Guid.NewGuid():N}")
            .WithStartDate(Today.AddDays(startsInDays))
            .WithRegistrationOpensOn(Today.AddDays(startsInDays - 30))
            .WithAgeGroups(meet.AgeGroups)
            .Build();

        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/meets/{meetSlug}", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    // An athlete of the club since a year ago, by default with a kennitala that matches the date of birth.
    internal static async Task<string> CreateLifterAsync(
        HttpClient adminClient,
        int clubId,
        DateOnly? dateOfBirth = null,
        DateOnly? clubStartDate = null,
        bool withKennitala = true,
        string? firstName = null)
    {
        DateOnly born = dateOfBirth ?? AdultDateOfBirth();
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(adminClient, born, clubId, clubStartDate ?? Today.AddYears(-1), firstName);

        if (withKennitala)
        {
            await KennitalaTestApi.SaveAsync(adminClient, slug, KennitalaTestApi.KennitalaFor(born));
        }

        return slug;
    }

    internal static Task<HttpResponseMessage> GetAsync(HttpClient client, string meetSlug, string? clubSlug = null) =>
        client.GetAsync(
            clubSlug is null ? $"/meets/{meetSlug}/nominations" : $"/meets/{meetSlug}/nominations?club={clubSlug}",
            CancellationToken.None);

    internal static async Task<MeetNominations> ReadAsync(HttpClient client, string meetSlug, string? clubSlug = null)
    {
        HttpResponseMessage response = await GetAsync(client, meetSlug, clubSlug);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MeetNominations>(CancellationToken.None))!;
    }

    internal static Task<HttpResponseMessage> PostAsync(HttpClient client, string meetSlug, string athleteSlug, string ageCategorySlug, int weightCategoryId) =>
        client.PostAsJsonAsync(
            $"/meets/{meetSlug}/nominations",
            new CreateNominationCommand(athleteSlug, ageCategorySlug, weightCategoryId),
            CancellationToken.None);

    internal static Task<HttpResponseMessage> PostWithExemptionAsync(HttpClient client, string meetSlug, string athleteSlug, string ageCategorySlug, int weightCategoryId) =>
        client.PostAsJsonAsync(
            $"/meets/{meetSlug}/nominations",
            new CreateNominationCommand(athleteSlug, ageCategorySlug, weightCategoryId, HasBoardExemption: true),
            CancellationToken.None);

    internal static Task<HttpResponseMessage> RemoveAsync(HttpClient client, string meetSlug, int nominationId, string reason) =>
        client.PostAsJsonAsync(
            $"/meets/{meetSlug}/nominations/{nominationId}/removal",
            new RemoveNominationCommand(reason),
            CancellationToken.None);

    internal static async Task<AllMeetNominations> ReadAllAsync(HttpClient adminClient, string meetSlug)
    {
        HttpResponseMessage response = await adminClient.GetAsync($"/meets/{meetSlug}/nominations/all", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AllMeetNominations>(CancellationToken.None))!;
    }

    internal static async Task<NominationCandidateCheck> CheckAsync(HttpClient adminClient, string meetSlug, string athleteSlug)
    {
        HttpResponseMessage response = await adminClient.GetAsync($"/meets/{meetSlug}/nominations/check?athlete={athleteSlug}", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<NominationCandidateCheck>(CancellationToken.None))!;
    }

    // The first weight class the global admin's check offers the lifter in the given age category.
    internal static async Task<int> AdminOfferedWeightCategoryIdAsync(HttpClient adminClient, string meetSlug, string athleteSlug, string ageCategorySlug = "open")
    {
        NominationCandidateCheck check = await CheckAsync(adminClient, meetSlug, athleteSlug);
        return check.Options.Single(o => o.Slug == ageCategorySlug).WeightCategories[0].WeightCategoryId;
    }

    internal static Task<HttpResponseMessage> PutAsync(HttpClient client, string meetSlug, int nominationId, string ageCategorySlug, int weightCategoryId) =>
        client.PutAsJsonAsync(
            $"/meets/{meetSlug}/nominations/{nominationId}",
            new ChangeNominationCommand(ageCategorySlug, weightCategoryId),
            CancellationToken.None);

    internal static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string meetSlug, int nominationId) =>
        client.DeleteAsync($"/meets/{meetSlug}/nominations/{nominationId}", CancellationToken.None);

    // The first weight class the page offers the lifter in the open class.
    internal static async Task<int> OfferedWeightCategoryIdAsync(HttpClient client, string meetSlug, string athleteSlug)
    {
        MeetNominations page = await ReadAsync(client, meetSlug);
        return page.Others
            .Single(l => l.AthleteSlug == athleteSlug)
            .Options.Single(o => o.Slug == "open")
            .WeightCategories[0].WeightCategoryId;
    }

    internal static async Task<int> RegisterAsync(HttpClient client, string meetSlug, string athleteSlug)
    {
        int weightCategoryId = await OfferedWeightCategoryIdAsync(client, meetSlug, athleteSlug);
        HttpResponseMessage response = await PostAsync(client, meetSlug, athleteSlug, "open", weightCategoryId);
        response.EnsureSuccessStatusCode();
        CreatedNomination? created = await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None);
        return created!.NominationId;
    }

    internal static Task<HttpResponseMessage> PostRequestAsync(HttpClient lifterClient, string meetSlug, string ageCategorySlug, int weightCategoryId) =>
        lifterClient.PostAsJsonAsync(
            $"/meets/{meetSlug}/nominations/requests",
            new RequestNominationCommand(ageCategorySlug, weightCategoryId),
            CancellationToken.None);

    // Approves the request in the open class it asked for, as the approving admin saw it.
    internal static Task<HttpResponseMessage> ApproveAsync(HttpClient client, string meetSlug, int nominationId, int weightCategoryId) =>
        client.PostAsJsonAsync(
            $"/meets/{meetSlug}/nominations/{nominationId}/approval",
            new ApproveNominationRequestCommand("open", weightCategoryId, "open", weightCategoryId),
            CancellationToken.None);

    // Every stored row of the meet, withdrawn ones included, with the lifter's slug.
    internal static async Task<List<StoredNomination>> GetStoredNominationsAsync(CollectionFixture fixture, string meetSlug)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await (
            from n in dbContext.Set<Nomination>().AsNoTracking()
            join m in dbContext.Set<Meet>() on n.MeetId equals m.MeetId
            join a in dbContext.Set<Athlete>() on n.AthleteId equals a.AthleteId
            where m.Slug == meetSlug
            select new StoredNomination(a.Slug, n))
            .ToListAsync(CancellationToken.None);
    }

    internal static async Task<Nomination> GetNominationAsync(CollectionFixture fixture, int nominationId)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<Nomination>()
            .AsNoTracking()
            .SingleAsync(n => n.NominationId == nominationId, CancellationToken.None);
    }

    // Registers the lifter as a global admin in the given offered class of the age category, and answers its limit.
    internal static async Task<(int NominationId, decimal Limit)> RegisterInClassAsync(
        HttpClient adminClient,
        string meetSlug,
        string athleteSlug,
        int classIndex = 0,
        string ageCategorySlug = "open")
    {
        NominationCandidateCheck check = await CheckAsync(adminClient, meetSlug, athleteSlug);
        NominationWeightCategoryOption weightCategory = check.Options.Single(o => o.Slug == ageCategorySlug).WeightCategories[classIndex];
        HttpResponseMessage response = await PostAsync(adminClient, meetSlug, athleteSlug, ageCategorySlug, weightCategory.WeightCategoryId);
        response.EnsureSuccessStatusCode();
        CreatedNomination? created = await response.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None);
        return (created!.NominationId, decimal.Parse(weightCategory.Title, System.Globalization.CultureInfo.InvariantCulture));
    }

    internal static async Task<HttpResponseMessage> WeighInAsync(HttpClient adminClient, string meetSlug, string athleteSlug, decimal bodyWeight, string? ageCategorySlug = null)
    {
        int meetId = await MeetIdAsync(adminClient, meetSlug);
        return await adminClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants",
            new AddParticipantCommand(athleteSlug, bodyWeight, ageCategorySlug),
            CancellationToken.None);
    }

    internal static async Task<int> MeetIdAsync(HttpClient adminClient, string meetSlug)
    {
        MeetDetails? details = await adminClient.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None);
        return details!.MeetId;
    }

    internal static async Task<List<AwaitingWeighInLifter>> ReadAwaitingWeighInAsync(HttpClient adminClient, string meetSlug)
    {
        HttpResponseMessage response = await adminClient.GetAsync($"/meets/{meetSlug}/nominations/awaiting-weigh-in", CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<AwaitingWeighInLifter>>(CancellationToken.None))!;
    }

    // Records a result in a new meet on the given day, by default with a good lift in every discipline.
    internal static async Task<int> CompeteAsync(
        HttpClient adminClient,
        RecordComputationChannel channel,
        string athleteSlug,
        DateOnly meetOn,
        decimal bodyWeight,
        string? ageCategorySlug = null,
        bool disqualified = false,
        bool withAttempts = true,
        bool publishedResults = true)
    {
        CreateMeetCommand meetCommand = new CreateMeetCommandBuilder()
            .WithStartDate(meetOn)
            .WithPublishedResults(publishedResults)
            .Build();
        HttpResponseMessage meetResponse = await adminClient.PostAsJsonAsync("/meets", meetCommand, CancellationToken.None);
        meetResponse.EnsureSuccessStatusCode();
        int meetId = await MeetIdAsync(adminClient, meetResponse.Headers.Location!.ToString().TrimStart('/'));

        HttpResponseMessage participantResponse = await adminClient.PostAsJsonAsync(
            $"/meets/{meetId}/participants",
            new AddParticipantCommand(athleteSlug, bodyWeight, ageCategorySlug),
            CancellationToken.None);
        participantResponse.EnsureSuccessStatusCode();
        int participationId = (await participantResponse.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;

        if (withAttempts)
        {
            Discipline[] disciplines = disqualified ? [Discipline.Squat] : [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

            foreach (Discipline discipline in disciplines)
            {
                RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(100.0m).WithGood(true).Build();
                HttpResponseMessage response = await adminClient.PutAsJsonAsync(
                    $"/meets/{meetId}/participants/{participationId}/attempts/{(int)discipline}/1",
                    command,
                    CancellationToken.None);
                response.EnsureSuccessStatusCode();
            }

            await channel.WaitUntilDrainedAsync(TestContext.Current.CancellationToken);
        }

        return participationId;
    }
}
