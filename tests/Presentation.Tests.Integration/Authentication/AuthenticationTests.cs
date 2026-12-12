namespace CleanModelContextProtocol.Presentation.Tests.Integration.Authentication;

using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Shouldly;
using Xunit;

public class AuthenticationTests : IDisposable
{
    private const string Authority = "https://login.example.com";
    private const string Audience = "https://mcp.example.com";

    private static readonly SymmetricSecurityKey SigningKey = new(Encoding.UTF8.GetBytes("a-test-signing-key-that-is-long-enough-for-hs256"));

    private readonly ModelContextProtocolApplication application = new(
        settings: new Dictionary<string, string?>
        {
            ["Authentication:Authority"] = Authority,
            ["Authentication:Audience"] = Audience,
            ["Authentication:Scopes:0"] = "mcp:tools"
        },
        configureServices: services => services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.Configuration = new OpenIdConnectConfiguration { Issuer = Authority };
            options.TokenValidationParameters.IssuerSigningKey = SigningKey;
            options.TokenValidationParameters.ValidIssuer = Authority;
        }));

    [Fact]
    public async Task Mcp_WithoutToken_ShouldReturn_UnauthorizedWithResourceMetadata()
    {
        // Arrange
        using var client = this.application.CreateClient();
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");

        // Act
        using var response = await client.PostAsync(new Uri("http://localhost/mcp"), content);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldContain("resource_metadata=\"http://localhost/.well-known/oauth-protected-resource/mcp\"");
    }

    [Fact]
    public async Task ResourceMetadata_ShouldReturn_AuthorizationServer()
    {
        // Arrange
        using var client = this.application.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("http://localhost/.well-known/oauth-protected-resource/mcp"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var metadata = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        metadata.RootElement.GetProperty("resource").GetString()!.ShouldBe(Audience);
        metadata.RootElement.GetProperty("authorization_servers")[0].GetString()!.ShouldBe(Authority);
        metadata.RootElement.GetProperty("scopes_supported")[0].GetString()!.ShouldBe("mcp:tools");
    }

    [Fact]
    public async Task Mcp_WithWrongAudience_ShouldReturn_Unauthorized()
    {
        // Arrange
        using var client = this.application.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("https://someone-else.example.com"));
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");

        // Act
        using var response = await client.PostAsync(new Uri("http://localhost/mcp"), content);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Mcp_WithToken_ShouldList_Tools()
    {
        // Arrange
        using var httpClient = this.application.CreateClient();
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(Audience));

        await using var client = await McpClient.CreateAsync(
            new HttpClientTransport(
                new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp") },
                httpClient,
                null,
                false),
            new McpClientOptions { ClientInfo = new Implementation { Name = "test-client", Version = "1.0" } });

        // Act
        var tools = await client.ListToolsAsync();

        // Assert
        tools.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task ListTools_WithoutWriteScope_ShouldLeaveOut_ReviewWrites()
    {
        // Arrange
        await using var client = await this.CreateMcpClientAsync(CreateToken(Audience, new Claim("scope", "reviews.read")));

        // Act
        var tools = (await client.ListToolsAsync()).Select(tool => tool.Name).ToList();

        // Assert
        tools.ShouldContain("reviews_list");
        tools.ShouldNotContain("reviews_write");
        tools.ShouldNotContain("reviews_delete");
    }

    [Theory]
    [InlineData("reviews_write")]
    [InlineData("reviews_delete")]
    public async Task CallTool_WithoutWriteScope_ShouldBe_Refused(string tool)
    {
        // Arrange
        await using var client = await this.CreateMcpClientAsync(CreateToken(Audience));
        var arguments = new Dictionary<string, object?> { ["reviewId"] = Guid.NewGuid(), ["stars"] = 3 };

        // Act
        var exception = await Should.ThrowAsync<McpException>(async () => await client.CallToolAsync(tool, arguments));

        // Assert
        exception.Message.ShouldContain("requires authorization");
    }

    [Theory]
    [InlineData("scope", "reviews.write")]
    [InlineData("scope", "openid reviews.write")]
    [InlineData("scp", "reviews.write")]
    public async Task ListTools_WithWriteScope_ShouldInclude_ReviewWrites(string claim, string value)
    {
        // Arrange
        await using var client = await this.CreateMcpClientAsync(CreateToken(Audience, new Claim(claim, value)));

        // Act
        var tools = (await client.ListToolsAsync()).Select(tool => tool.Name).ToList();

        // Assert
        tools.ShouldContain("reviews_write");
        tools.ShouldContain("reviews_delete");
    }

    [Fact]
    public async Task CallTool_WithWriteScope_ShouldWriteAndDelete_Review()
    {
        // Arrange
        // Two scope claims, which the token carries as an array, the way dotnet user-jwts writes them.
        await using var client = await this.CreateMcpClientAsync(CreateToken(Audience, new Claim("scope", "openid"), new Claim("scope", "reviews.write")));
        var listed = await client.CallToolAsync("reviews_list");
        using var page = JsonDocument.Parse(listed.Content.OfType<TextContentBlock>().First().Text);
        var reviewId = page.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();

        // Act
        var written = await client.CallToolAsync("reviews_write", new Dictionary<string, object?> { ["reviewId"] = reviewId, ["stars"] = 4 });
        var deleted = await client.CallToolAsync("reviews_delete", new Dictionary<string, object?> { ["reviewId"] = reviewId });

        // Assert
        written.IsError.ShouldNotBe(true);
        deleted.IsError.ShouldNotBe(true);
    }

    public void Dispose()
    {
        this.application.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task<McpClient> CreateMcpClientAsync(string token)
    {
        var httpClient = this.application.CreateClient();
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await McpClient.CreateAsync(
            new HttpClientTransport(
                new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp") },
                httpClient,
                null,
                true),
            new McpClientOptions { ClientInfo = new Implementation { Name = "test-client", Version = "1.0" } });
    }

    private static string CreateToken(string audience, params Claim[] scopes)
    {
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Authority,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim("sub", "test-user"), .. scopes]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
        });
    }
}
