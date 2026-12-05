namespace CleanModelContextProtocol.Presentation.Extensions;

using System.Diagnostics.CodeAnalysis;
using Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
#if includeAuth
using Presentation.Authentication;
#endif
#if includeRateLimiting
using Presentation.RateLimiting;
#endif
using Presentation.Security;
using Serilog;

[ExcludeFromCodeCoverage]
public static class WebApplicationExtensions
{
    public static WebApplication ConfigureApplication(this WebApplication app)
    {
        #region Database

        _ = app.Services.InitialiseInfrastructure(app.Configuration.GetValue<bool>("Database:SeedSampleData"));

        #endregion Database

        #region Security

        _ = app.UseSecurityHeaders();

        // Browsers send an Origin; the MCP spec asks servers to refuse ones they don't expect.
        _ = app.UseOriginCheck("/mcp", app.Configuration);

        // HSTS tells browsers to only use HTTPS from then on, so it's left off in Development.
        if (!app.Environment.IsDevelopment())
        {
            _ = app.UseHsts();
        }

        _ = app.UseHttpsRedirection();

        #endregion Security

        #region Logging

        _ = app.UseSerilogRequestLogging();

        #endregion Logging

#if includeRateLimiting
        #region Rate Limiting

        // After the error handlers, so a 429 gets the same body as any other error, and before authentication, so a
        // client over its limit is turned away before its token is checked.
        _ = app.UseRateLimiting(app.Configuration);

        #endregion Rate Limiting

#endif
#if includeAuth
        #region Authentication

        if (AuthenticationSettings.FromConfiguration(app.Configuration).Enabled)
        {
            _ = app.UseAuthentication();
        }

        _ = app.UseAuthorization();

        #endregion Authentication

#endif
        #region Health

        // Liveness runs no checks, so it only fails when the process can't answer. Readiness checks the database.
#if includeAuth
        // They aren't behind authorization, so they answer without a token.
#endif
        _ = app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        _ = app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

        #endregion Health

        #region Model Context Protocol

#if includeAuth
        _ = app.MapMcp("/mcp").RequireAuthorization();
#else
        _ = app.MapMcp("/mcp");
#endif

        #endregion Model Context Protocol

        return app;
    }
}
