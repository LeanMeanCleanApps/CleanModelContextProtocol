namespace CleanModelContextProtocol.Presentation.Tests.Integration.Security;

using System.Net;
using System.Text;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

public class OriginCheckTests : IDisposable
{
    private readonly ModelContextProtocolApplication application = new(settings: new Dictionary<string, string?>
    {
        ["Mcp:AllowedOrigins:0"] = "https://chat.example.com"
    });

    [Theory]
    [InlineData("https://evil.example.com")]
    [InlineData("null")]
    public async Task Mcp_WithUnknownOrigin_ShouldReturn_Forbidden(string origin)
    {
        // Arrange
        using var client = this.application.CreateClient();
        using var request = CreateRequest(origin);

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://localhost:7325")]
    [InlineData("https://chat.example.com")]
    public async Task Mcp_WithNoLocalOrAllowedOrigin_ShouldNotReturn_Forbidden(string? origin)
    {
        // Arrange
        using var client = this.application.CreateClient();
        using var request = CreateRequest(origin);

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        response.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Health_WithUnknownOrigin_ShouldReturn_Healthy()
    {
        // Arrange
        using var client = this.application.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("http://localhost/health/live"));
        request.Headers.Add("Origin", "https://evil.example.com");

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public void Dispose()
    {
        this.Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.application.Dispose();
        }
    }

    private static HttpRequestMessage CreateRequest(string? origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri("http://localhost/mcp"))
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return request;
    }
}
