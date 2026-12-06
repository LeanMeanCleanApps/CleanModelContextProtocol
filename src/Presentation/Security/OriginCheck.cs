namespace CleanModelContextProtocol.Presentation.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>
/// Checks the <c>Origin</c> header on requests to the MCP endpoint, as the MCP spec asks servers to, so a web page can't
/// reach the server through DNS rebinding. A request without an <c>Origin</c>, such as one from a desktop client, is let
/// through. A browser request must come from localhost or from an origin in <c>Mcp:AllowedOrigins</c>, or it gets a 403.
/// </summary>
public static partial class OriginCheck
{
    public const string SectionName = "Mcp:AllowedOrigins";

    private static readonly string[] LoopbackHosts = ["localhost", "127.0.0.1", "[::1]"];

    /// <summary>
    /// Whether a request with this <c>Origin</c> may reach the MCP endpoint.
    /// </summary>
    /// <param name="origin">The request's <c>Origin</c> header, or null when it has none.</param>
    /// <param name="allowedOrigins">The extra origins allowed, such as <c>https://chat.example.com</c>.</param>
    /// <returns>True when there's no origin, it's on localhost on any port, or it's one of the allowed origins.</returns>
    public static bool IsAllowed(string? origin, IReadOnlyCollection<string> allowedOrigins)
    {
        if (string.IsNullOrEmpty(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        return LoopbackHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)
            || allowedOrigins.Any(allowed => string.Equals(allowed.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Refuses requests under <paramref name="path"/> whose <c>Origin</c> isn't allowed.
    /// </summary>
    /// <param name="app">The application to add the check to.</param>
    /// <param name="path">The path to guard, such as <c>/mcp</c>.</param>
    /// <param name="configuration">The settings to read <c>Mcp:AllowedOrigins</c> from.</param>
    /// <returns>The application, for chaining.</returns>
    public static IApplicationBuilder UseOriginCheck(this IApplicationBuilder app, PathString path, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection(SectionName).Get<string[]>() ?? [];

        return app.UseWhen(
            context => context.Request.Path.StartsWithSegments(path),
            branch => branch.Use(async (context, next) =>
            {
                string? origin = context.Request.Headers.Origin;

                if (!IsAllowed(origin, allowedOrigins))
                {
                    // This runs before request logging, so without it a refused browser client leaves no trace.
                    LogRefused(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(OriginCheck)), origin);
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                await next(context);
            }));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused a request to the MCP endpoint from origin {Origin}, which isn't localhost or in Mcp:AllowedOrigins")]
    private static partial void LogRefused(ILogger logger, string? origin);
}
