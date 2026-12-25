using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class MeetRequestCardTests : IDisposable
{
    private const string MeetSlug = "islandsmot-unglinga";
    private static readonly DateOnly StartDate = new(2027, 2, 6);
    private static readonly DateOnly AnswerBy = new(2027, 1, 16);

    private readonly BunitContext _context = new();
    private RequestHandler? _handler;

    [Fact]
    public void OffersToAsk_WhenTheLifterMayCompete()
    {
        // Arrange
        Register(linked: true, [], [Requestable([])]);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Viltu keppa?"));
        cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Félagið þitt, Stjarnan, samþykkir og skráir þig í síðasta lagi 16.01.2027.");
        cut.Find(".meet-request-ask").TextContent.ShouldBe("Óska eftir skráningu");
    }

    [Fact]
    public void ShowsWhy_InsteadOfTheButton_WhenTheLifterCannotCompete()
    {
        // Arrange
        Register(linked: true, [], [Requestable([ErrorCodes.NominationsMembershipTooShort])]);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.ShouldBe("Þú getur ekki keppt á þessu móti"));
        cut.Find(".meet-request-why").TextContent.ShouldBe("Þú byrjaðir í félagi 01.12.2026. Á meistaramóti þarf að hafa verið í félagi frá 06.11.2026.");
        cut.FindAll(".meet-request-ask").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsWaitingRequest_WithTheLastDayAndWithdraw()
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Waiting)], []);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-card .claim-row-title").TextContent.Trim().ShouldBe("Bíður samþykkis félags"));
        cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Opinn flokkur · 69 kg · félagið þarf að svara í síðasta lagi 16.01.2027");
        cut.Find(".meet-request-withdraw").TextContent.ShouldBe("Draga til baka");
    }

    [Fact]
    public void WithdrawsTheRequest_AndReloads()
    {
        // Arrange
        Register(linked: true, [Mine(MyRegistrationStatus.Waiting)], []);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-withdraw"));

        // Act
        cut.Find(".meet-request-withdraw").Click();

        // Assert
        cut.WaitForAssertion(() => _handler!.Deleted.ShouldContain($"/meets/{MeetSlug}/nominations/requests/7"));
    }

    [Fact]
    public void ShowsNothingAndAsksNothing_WithoutALinkedAthlete()
    {
        // Arrange
        Register(linked: false, [], [Requestable([])]);

        // Act
        IRenderedComponent<MeetRequestCard> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler!.Requested.ShouldContain("/users/me"));
        cut.FindAll(".meet-request-card").ShouldBeEmpty();
        _handler!.Requested.ShouldNotContain("/users/me/nominations");
    }

    [Fact]
    public void SendsTheRequest_WithTheChosenClassesAndKennitala()
    {
        // Arrange
        Register(linked: true, [], [Requestable([], hasKennitala: false)]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));
        cut.Find(".meet-request-ask").Click();

        // Act
        cut.Find("#request-nomination-dialog-weight").Change("4");
        cut.Find("#request-nomination-dialog-kennitala").Input("010190-2939");
        cut.Find("#request-nomination-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => _handler!.Sent.ShouldHaveSingleItem().ShouldBe(new RequestNominationCommand("open", 4, "010190-2939")));
    }

    [Fact]
    public void Dialog_PrefillsTheClassOfTheLatestRecentResult_WithTheMeetDate()
    {
        // Arrange
        Register(linked: true, [], [Requestable([]) with { SuggestedWeightCategoryId = 4, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));

        // Act
        cut.Find(".meet-request-ask").Click();

        // Assert
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe("4");
        cut.Find(".request-nomination-suggested").TextContent.ShouldBe("Úr síðasta mótinu þínu, 14.03.2026.");
        cut.Find("#request-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void Dialog_SendsAnotherChosenClass_AndDropsTheSuggestionLine()
    {
        // Arrange
        Register(linked: true, [], [Requestable([]) with { SuggestedWeightCategoryId = 4, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));
        cut.Find(".meet-request-ask").Click();

        // Act
        cut.Find("#request-nomination-dialog-weight").Change("3");
        cut.Find("#request-nomination-dialog form").Submit();

        // Assert
        cut.FindAll(".request-nomination-suggested").ShouldBeEmpty();
        cut.WaitForAssertion(() => _handler!.Sent.ShouldHaveSingleItem().ShouldBe(new RequestNominationCommand("open", 3, null)));
    }

    [Fact]
    public void Dialog_LeavesTheClassEmpty_WhenTheMeetDoesNotOfferTheSuggestedClass()
    {
        // Arrange
        Register(linked: true, [], [Requestable([]) with { SuggestedWeightCategoryId = 9, SuggestedFromMeetOn = new DateOnly(2026, 3, 14) }]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));

        // Act
        cut.Find(".meet-request-ask").Click();

        // Assert
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
        cut.FindAll(".request-nomination-suggested").ShouldBeEmpty();
        cut.Find("#request-nomination-dialog button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Theory]
    [InlineData(4, "4")]
    [InlineData(5, "")]
    public void Dialog_KeepsTheClass_OnlyWhenTheNewAgeCategoryOffersIt(int suggested, string expected)
    {
        // Arrange
        Register(linked: true, [], [TwoCategoryRequestable(suggested)]);
        IRenderedComponent<MeetRequestCard> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".meet-request-ask"));
        cut.Find(".meet-request-ask").Click();
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe(suggested.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Act
        cut.Find("#request-nomination-dialog-age").Change("open");

        // Assert
        cut.Find("#request-nomination-dialog-weight").GetAttribute("value").ShouldBe(expected);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static RequestableMeet Requestable(IReadOnlyList<string> refusals, bool hasKennitala = true) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            StartDate,
            IsChampionship: true,
            MeetAgeGroups.None,
            AnswerBy,
            "Stjarnan",
            hasKennitala,
            refusals,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 11, 6),
            refusals.Count == 0 ? [new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")])] : []);

    private static RequestableMeet TwoCategoryRequestable(int suggested) => Requestable([]) with
    {
        Options =
        [
            new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69"), new(5, "47")]),
            new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")]),
        ],
        SuggestedWeightCategoryId = suggested,
        SuggestedFromMeetOn = new DateOnly(2026, 3, 14),
    };

    private static MyRegistration Mine(MyRegistrationStatus status) =>
        new(
            MeetSlug,
            "Íslandsmeistaramót unglinga",
            StartDate,
            MeetAgeGroups.None,
            "Opinn flokkur",
            "69",
            status,
            null,
            [],
            new DateOnly(2020, 1, 1),
            new DateOnly(2026, 11, 6),
            7,
            AnswerBy,
            null);

    private IRenderedComponent<MeetRequestCard> Render() =>
        _context.Render<MeetRequestCard>(parameters => parameters.Add(p => p.Meet, ClubRegistrationBarTests.Meet()));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(bool linked, IReadOnlyList<MyRegistration> mine, IReadOnlyList<RequestableMeet> requestable)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new RequestHandler(linked, mine, requestable);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.AddAuthorization().SetAuthorized("sigga");
    }

    private sealed class RequestHandler(bool linked, IReadOnlyList<MyRegistration> mine, IReadOnlyList<RequestableMeet> requestable) : HttpMessageHandler
    {
        private readonly List<string> _requested = [];
        private readonly List<string> _deleted = [];
        private readonly List<RequestNominationCommand> _sent = [];

        internal IReadOnlyList<string> Requested
        {
            get
            {
                lock (_requested)
                {
                    return [.. _requested];
                }
            }
        }

        internal IReadOnlyList<string> Deleted
        {
            get
            {
                lock (_deleted)
                {
                    return [.. _deleted];
                }
            }
        }

        internal IReadOnlyList<RequestNominationCommand> Sent
        {
            get
            {
                lock (_sent)
                {
                    return [.. _sent];
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.PathAndQuery;

            if (request.Method == HttpMethod.Delete)
            {
                lock (_deleted)
                {
                    _deleted.Add(path);
                }

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Post)
            {
                RequestNominationCommand? command = await request.Content!.ReadFromJsonAsync<RequestNominationCommand>(cancellationToken);

                lock (_sent)
                {
                    _sent.Add(command!);
                }

                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new CreatedNomination(8)) };
            }

            lock (_requested)
            {
                _requested.Add(path);
            }

            object body = path switch
            {
                "/users/me" => new CurrentUser(linked ? new CurrentUserAthlete("sigga", "Sigríður Jónsdóttir") : null, null),
                "/users/me/nominations" => mine,
                "/users/me/nominations/requestable" => requestable,
                _ => throw new InvalidOperationException(path),
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }
    }
}
