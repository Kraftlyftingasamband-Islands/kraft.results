using System.Net;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetResultsGroupsTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly RecordingHandler _handler = new();
    private readonly HttpClient _httpClient;

    public MeetResultsGroupsTests()
    {
        _httpClient = new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://images.example.com" })
            .Build());
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task KeepsNextAttemptOnSameParticipation_WhenSavingSwapsPlaces()
    {
        // Arrange
        MeetParticipation leader = MakeParticipation(1, "Lifter A", rank: 1);
        MeetParticipation chaser = MakeParticipation(2, "Lifter B", rank: 2);

        IRenderedComponent<MeetResultsGroups> cut = null!;
        EventCallback onSaved = EventCallback.Factory.Create(this, () =>
            cut.Render(p => p.Add(c => c.Participations, [leader with { Rank = 2 }, chaser with { Rank = 1 }])));

        cut = _context.Render<MeetResultsGroups>(p => p
            .Add(c => c.Participations, [leader, chaser])
            .Add(c => c.IncludedDisciplines, new Dictionary<Discipline, bool> { [Discipline.Deadlift] = true })
            .Add(c => c.ShowIpfPoints, false)
            .Add(c => c.ShowClubs, false)
            .Add(c => c.IsAdmin, true)
            .Add(c => c.OnBodyWeightUpdated, onSaved));

        // Act
        IElement secondLifterFirstDeadlift = cut.FindAll("button.pill-clickable")[3];
        await cut.InvokeAsync(() => secondLifterFirstDeadlift.Click());
        IElement input = cut.Find("input.inline-attempt-input");
        input.Id.ShouldBe("attempt-input-2-3-1");
        await cut.InvokeAsync(() => input.Input("100"));
        await cut.InvokeAsync(() => input.KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" }));

        // Assert
        IElement nextInput = cut.Find("input.inline-attempt-input");
        nextInput.Id.ShouldBe("attempt-input-2-3-2");

        await cut.InvokeAsync(() => nextInput.Input("110"));
        await cut.InvokeAsync(() => nextInput.KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" }));

        _handler.PutPaths.ShouldBe(
        [
            "/meets/1/participants/2/attempts/3/1",
            "/meets/1/participants/2/attempts/3/2",
        ]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _handler.Dispose();
    }

    private static MeetParticipation MakeParticipation(int id, string athlete, int rank) =>
        new(
            ParticipationId: id,
            MeetId: 1,
            Rank: rank,
            Athlete: athlete,
            AthleteSlug: athlete.ToLowerInvariant().Replace(' ', '-'),
            Gender: "M",
            YearOfBirth: 1990,
            AgeCategory: "Open",
            AgeCategorySlug: "open",
            WeightCategory: "83",
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 82.5m,
            Total: 0m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: []);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> PutPaths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Put)
            {
                PutPaths.Add(request.RequestUri!.AbsolutePath);
            }

            HttpStatusCode status = request.Method == HttpMethod.Get ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
