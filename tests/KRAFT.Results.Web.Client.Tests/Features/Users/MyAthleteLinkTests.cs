using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users;

public sealed class MyAthleteLinkTests : IDisposable
{
    private readonly BunitContext _context = new();
    private MeHandler? _handler;

    [Fact]
    public void RendersLinkToUsersAthlete_WhenUserHasOne()
    {
        // Arrange
        Register(new CurrentUser(new CurrentUserAthlete("sigridur-jonsdottir", "Sigríður Jónsdóttir"), null, null), signedIn: true);

        // Act
        IRenderedComponent<MyAthleteLink> cut = RenderLink();

        // Assert
        cut.WaitForAssertion(() => cut.Find("a").GetAttribute("href").ShouldBe("athletes/sigridur-jonsdottir"));
        cut.Find("a").TextContent.ShouldBe("Mín síða");
    }

    [Fact]
    public void RendersNothing_WhenUserHasNoAthlete()
    {
        // Arrange
        Register(new CurrentUser(null, null, null), signedIn: true);

        // Act
        IRenderedComponent<MyAthleteLink> cut = RenderLink();

        // Assert
        cut.WaitForAssertion(() => _handler!.Requests.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void NeverAsks_WhenVisitor()
    {
        // Arrange
        Register(new CurrentUser(new CurrentUserAthlete("sigridur-jonsdottir", "Sigríður Jónsdóttir"), null, null), signedIn: false);

        // Act
        IRenderedComponent<MyAthleteLink> cut = RenderLink();

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
        _handler!.Requests.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static RenderFragment LinkTo(CurrentUserAthlete athlete) => builder =>
    {
        builder.OpenElement(0, "a");
        builder.AddAttribute(1, "href", $"athletes/{athlete.Slug}");
        builder.AddContent(2, "Mín síða");
        builder.CloseElement();
    };

    private IRenderedComponent<MyAthleteLink> RenderLink()
    {
        RenderFragment<CurrentUserAthlete> childContent = LinkTo;
        return _context.Render<MyAthleteLink>(parameters => parameters.Add(p => p.ChildContent, childContent));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUser me, bool signedIn)
    {
        _handler = new MeHandler(me);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (signedIn)
        {
            authorization.SetAuthorized("sigga");
        }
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
