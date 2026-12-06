namespace CleanModelContextProtocol.Presentation.Tests.Integration.Authentication;

using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

public class DevelopmentTokenTests : IDisposable
{
    private const string Issuer = "dotnet-user-jwts";
    private const string Audience = "http://localhost";

    private static readonly byte[] KeyBytes = Encoding.UTF8.GetBytes("a-development-signing-key-for-the-tests-1234");

    // What dotnet user-jwts writes: the issuer and audiences in appsettings.Development.json, the key in user secrets.
    private readonly ModelContextProtocolApplication application = new(settings: new Dictionary<string, string?>
    {
        ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
        ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Audience,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Id"] = "test",
        ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
        ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(KeyBytes),
        ["Authentication:Schemes:Bearer:SigningKeys:0:Length"] = "32"
    });

    [Fact]
    public async Task Mcp_WithoutToken_ShouldReturn_Unauthorized()
    {
        // Arrange
        using var client = this.application.CreateClient();
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");

        // Act
        using var response = await client.PostAsync(new Uri("http://localhost/mcp"), content);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Mcp_WithDevelopmentToken_ShouldNotReturn_Unauthorized()
    {
        // Arrange
        using var client = this.application.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(KeyBytes));
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");

        // Act
        using var response = await client.PostAsync(new Uri("http://localhost/mcp"), content);

        // Assert
        response.StatusCode.ShouldNotBe(HttpStatusCode.Unauthorized);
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

    private static string CreateToken(byte[] key)
    {
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity([new Claim("sub", "developer")]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256)
        });
    }
}
