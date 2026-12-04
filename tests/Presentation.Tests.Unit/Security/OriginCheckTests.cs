namespace CleanModelContextProtocol.Presentation.Tests.Unit.Security;

using Presentation.Security;
using Shouldly;
using Xunit;

public class OriginCheckTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://localhost:7325")]
    [InlineData("https://localhost")]
    [InlineData("http://127.0.0.1:6274")]
    [InlineData("http://[::1]:7320")]
    [InlineData("https://chat.example.com")]
    [InlineData("https://chat.example.com/")]
    public void IsAllowed_ShouldReturn_True_WhenOriginIsMissingLocalOrAllowed(string? origin)
    {
        // Act
        var result = OriginCheck.IsAllowed(origin, ["https://chat.example.com"]);

        // Assert
        result.ShouldBeTrue();
    }

    [Theory]
    [InlineData("https://evil.example.com")]
    [InlineData("http://chat.example.com")]
    [InlineData("https://localhost.evil.example.com")]
    [InlineData("null")]
    [InlineData("file://localhost")]
    public void IsAllowed_ShouldReturn_False_WhenOriginIsNotAllowed(string origin)
    {
        // Act
        var result = OriginCheck.IsAllowed(origin, ["https://chat.example.com"]);

        // Assert
        result.ShouldBeFalse();
    }
}
