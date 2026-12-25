using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Clubs.MyClub;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs;

public sealed class MyClubLinkTests : IDisposable
{
    private readonly BunitContext _context = new();
    private MeHandler? _handler;

    [Fact]
    public void RendersLink_WhenUserAdministersClub()
    {
        // Arrange
        Register(new CurrentUser(null, new CurrentUserClub("stjarnan", "Stjarnan"), null));

        // Act
        IRenderedComponent<MyClubLink> cut = RenderLink();

        // Assert
        cut.WaitForAssertion(() => cut.Find("a").GetAttribute("href").ShouldBe("my-club"));
        cut.Find("a").TextContent.ShouldBe("Mitt félag");
    }

    [Fact]
    public void RendersNothing_WhenUserAdministersNoClub()
    {
        // Arrange
        Register(new CurrentUser(new CurrentUserAthlete("sigridur-jonsdottir", "Sigríður Jónsdóttir"), null, null));

        // Act
        IRenderedComponent<MyClubLink> cut = RenderLink();

        // Assert
        cut.WaitForAssertion(() => _handler!.Requests.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static RenderFragment LinkTo(CurrentUserClub club) => builder =>
    {
        builder.OpenElement(0, "a");
        builder.AddAttribute(1, "href", "my-club");
        builder.AddContent(2, "Mitt félag");
        builder.CloseElement();
    };

    private IRenderedComponent<MyClubLink> RenderLink()
    {
        RenderFragment<CurrentUserClub> childContent = LinkTo;
        return _context.Render<MyClubLink>(parameters => parameters.Add(p => p.ChildContent, childContent));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUser me)
    {
        _handler = new MeHandler(me);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.AddAuthorization().SetAuthorized("anna");
    }

    private sealed class MeHandler(CurrentUser me) : HttpMessageHandler
    {
        private int _requests;

        internal int Requests => Volatile.Read(ref _requests);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            request.RequestUri!.AbsolutePath.ShouldBe("/users/me");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(me) });
        }
    }
}
