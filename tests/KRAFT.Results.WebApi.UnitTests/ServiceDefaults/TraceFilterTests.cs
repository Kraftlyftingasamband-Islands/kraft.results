using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ServiceDefaults;

// A display's path holds its key and a reset page's path holds a reset token: neither may reach a trace.
public sealed class TraceFilterTests
{
    [Theory]
    [InlineData("/displays/abc123/audience")]
    [InlineData("/displays/abc123")]
    [InlineData("/displays/abc123/stream")]
    [InlineData("/Displays/abc123/audience")]
    [InlineData("/reset-password/token")]
    [InlineData("/health")]
    [InlineData("/alive")]
    public void LeavesOutIncomingRequest_WhosePathHoldsASecretOrIsAHealthCheck(string path)
    {
        // Act
        bool traced = TraceFilter.IsTracedRequest(new PathString(path));

        // Assert
        traced.ShouldBeFalse();
    }

    [Theory]
    [InlineData("/meets/bikarmot")]
    [InlineData("/meets/bikarmot/displays")]
    [InlineData("/displaysx")]
    public void TracesOtherIncomingRequests(string path)
    {
        // Act
        bool traced = TraceFilter.IsTracedRequest(new PathString(path));

        // Assert
        traced.ShouldBeTrue();
    }

    [Theory]
    [InlineData("https://api.example.com/displays/abc123/stream")]
    [InlineData("https://api.example.com/displays/abc123")]
    [InlineData("https://api.example.com/Displays/abc123")]
    public void LeavesOutOutgoingRequest_ForADisplay(string address)
    {
        // Act
        bool traced = TraceFilter.IsTracedOutgoingRequest(new Uri(address));

        // Assert
        traced.ShouldBeFalse();
    }

    [Theory]
    [InlineData("https://api.example.com/meets/bikarmot")]
    [InlineData("https://api.example.com/meets/bikarmot/displays")]
    public void TracesOtherOutgoingRequests(string address)
    {
        // Act
        bool traced = TraceFilter.IsTracedOutgoingRequest(new Uri(address));

        // Assert
        traced.ShouldBeTrue();
    }

    [Theory]
    [InlineData("/displays/abc123/stream")]
    [InlineData("displays/abc123/stream")]
    public void LeavesOutRelativeOutgoingRequest_ForADisplay(string address)
    {
        // Act
        bool traced = TraceFilter.IsTracedOutgoingRequest(new Uri(address, UriKind.Relative));

        // Assert
        traced.ShouldBeFalse();
    }
}
